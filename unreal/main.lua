-- Renpy Tools connector for games made with the Unreal Engine.
-- Lets the Renpy Tools app on the same computer read and change values while the game runs. It sends nothing anywhere else.
-- UE4SS (https://github.com/UE4SS-RE/RE-UE4SS, MIT) runs it. The app puts both here, and takes both out again.
-- It speaks like maker/RenpyTools.js and unity/Connector.cs.

local VERSION, MOST = 3, 64 << 20

-- JSON ---------------------------------------------------------------------------------------------
--
-- Lists have a sign of their own, because an empty one looks like an empty object otherwise.

local LIST = {}
local function A(t) return setmetatable(t or {}, LIST) end
local function isList(t) return type(t) == "table" and getmetatable(t) == LIST end
local function list(t) return isList(t) and t or A{} end
local function with(all, one)
    local made = A{ table.unpack(all or {}) }
    made[#made + 1] = one
    return made
end

local SIGNS = { ['"'] = '\\"', ["\\"] = "\\\\", ["\n"] = "\\n", ["\r"] = "\\r", ["\t"] = "\\t" }
local function quote(s) return '"' .. s:gsub('[%c"\\]', function(c) return SIGNS[c] or string.format("\\u%04x", c:byte()) end) .. '"' end
local function encode(v)
    local kind = type(v)
    if kind == "string" then return quote(v) end
    if kind == "number" then
        if v ~= v or v == math.huge or v == -math.huge then return "0" end
        if math.type(v) == "integer" then return tostring(v) end
        return v == math.floor(v) and math.abs(v) < 1e15 and string.format("%d", v) or string.format("%.14g", v)
    end
    if kind ~= "table" then return tostring(v) end
    local parts = {}
    if isList(v) then
        for i = 1, #v do parts[i] = encode(v[i]) end
        return "[" .. table.concat(parts, ",") .. "]"
    end
    for key, one in pairs(v) do parts[#parts + 1] = quote(tostring(key)) .. ":" .. encode(one) end
    return "{" .. table.concat(parts, ",") .. "}"
end

local ESCAPED = { b = "\b", f = "\f", n = "\n", r = "\r", t = "\t" }
local function decode(s)
    local at = 1
    local function space() at = s:find("%S", at) or #s + 1 end
    local function text()
        local parts = {}
        at = at + 1
        while true do
            local to = s:find('["\\]', at)
            parts[#parts + 1] = s:sub(at, to - 1)
            if s:sub(to, to) == '"' then at = to + 1 return table.concat(parts) end
            local sign = s:sub(to + 1, to + 1)
            at = to + 2
            if sign == "u" then
                local code = tonumber(s:sub(at, at + 3), 16)
                at = at + 4
                if code >= 0xd800 and code < 0xdc00 and s:sub(at, at + 1) == "\\u" then
                    code = 0x10000 + (code - 0xd800) * 0x400 + tonumber(s:sub(at + 2, at + 5), 16) - 0xdc00
                    at = at + 6
                end
                parts[#parts + 1] = utf8.char(code)
            else
                parts[#parts + 1] = ESCAPED[sign] or sign
            end
        end
    end
    local function value()
        space()
        local c = s:sub(at, at)
        if c == '"' then return text() end
        if c == "[" or c == "{" then
            local made, close, n = c == "[" and A{} or {}, c == "[" and "]" or "}", 0
            at = at + 1
            space()
            while s:sub(at, at) ~= close do
                if c == "[" then
                    n = n + 1
                    made[n] = value()
                else
                    local key = text()
                    space()
                    at = at + 1
                    made[key] = value()
                end
                space()
                if s:sub(at, at) == "," then at = at + 1 space()
                elseif s:sub(at, at) ~= close then error("not JSON at " .. at) end
            end
            at = at + 1
            return made
        end
        local word = s:match("^[%w.+-]+", at) or error("not JSON at " .. at)
        at = at + #word
        if word == "true" then return true elseif word == "false" then return false elseif word == "null" then return nil end
        return tonumber(word)
    end
    return value()
end

-- Values -------------------------------------------------------------------------------------------
--
-- A path is a list: where it starts, and the names that lead on from there, such as ["game", "PlayerSave", "Money"].
-- Starts: "game" (the game instance), "controller", "player" (whom you play), "world", or the name of a class, for the first
-- one of it. ["lib", "GameplayStatics"] is a library of the engine, ["asset", "/Game/..."] a file of the game, and
-- ["name", "..."] and ["text", "..."] make the engine's own kinds of text, for a function that wants one.
-- On the way: a number is a place in a list, from 0. ["[]", "key"] is an entry of a map. "Name()" calls something, and
-- ["()", "Name", what to pass...] does so with values. A path in a path is its value. {} takes what a function gives back.
-- Unreal adds numbers to the names in some of a game's own structures ("Money_4_18C9..."): the name before them is enough.

local errors = 0
local function log(what)
    errors = errors + 1
    if errors < 30 then print("[RenpyTools] " .. tostring(what) .. "\n") end
end
--- For the loops of UE4SS: an error that leaves one of them stops UE4SS for good.
local function calm(act)
    return function(...)
        local good, e = pcall(act, ...)
        if not good then log(e) end
    end
end
local GONE = "This is not there right now. Load a save first."
local function fail(what) error(what, 0) end
local function trim(s) return (s:gsub("^%s+", ""):gsub("%s+$", "")) end

local TEXTS = { FName = true, FString = true, FText = true, FUtf8String = true, FAnsiString = true }
local HOLDERS = { TArray = true, TMap = true, TSet = true, UScriptStruct = true }
local function kindOf(v)
    if type(v) ~= "userdata" then return type(v) end
    local good, kind = pcall(function() return v:type() end)
    return good and kind or "nothing"
end
local function isObject(v)
    local kind = kindOf(v)
    return type(v) == "userdata" and kind ~= "nothing" and not TEXTS[kind] and not HOLDERS[kind] and not kind:find("Property$")
end
--- Also false for an object that the engine has thrown away.
local function there(v)
    if v == nil or kindOf(v) == "nothing" then return false end
    if not isObject(v) then return true end
    local good, valid = pcall(function() return v:IsValid() end)
    return good and valid
end
local function need(v)
    if not there(v) then fail(GONE) end
    return v
end
--- A number, a text or a yes or no, or nil for everything else.
local function plain(v)
    local kind = type(v)
    if kind == "number" then return v == v and v or nil end
    if kind == "string" or kind == "boolean" then return v end
    if TEXTS[kindOf(v)] then return v:ToString() end
end
local function clean(name) return (name:gsub("_%d+_%x%x%x%x%x%x%x%x%x%x%x%x+$", "")) end
--- The key of an entry in a map as a text. A tag of the game counts as its name.
local function keyText(k)
    k = k:get()
    local simple = plain(k)
    if simple ~= nil then return tostring(simple) end
    if kindOf(k) == "UScriptStruct" then
        local good, tag = pcall(function() return k.TagName:ToString() end)
        return good and tag or nil
    end
end

local ROOTS, near = {}, {}
local function root(name)
    local one = near[name]
    if one and os.clock() - one[2] < 1 and there(one[1]) then return one[1] end
    local found
    if ROOTS[name] then found = ROOTS[name]() else found = FindFirstOf(name) end
    if not there(found) then return nil end
    near[name] = { found, os.clock() }
    return found
end
function ROOTS.game() return FindFirstOf("GameInstance") end
function ROOTS.controller()
    for _, one in ipairs(FindAllOf("PlayerController") or {}) do if there(one) and there(one.Player) then return one end end
end
function ROOTS.player()
    local mine = root("controller")
    return mine and mine.Pawn
end
function ROOTS.world()
    local mine = root("controller")
    return mine and mine:GetWorld()
end

local get, part
--- The real name of a member. It is looked for once for each kind of object.
local names = {}
local function nameIn(owner, key)
    local good, now = pcall(function() return owner[key] end)  -- a structure throws when it has no such name
    if good and now ~= nil and kindOf(now) ~= "nothing" then return key end
    local kind = isObject(owner) and owner:GetClass():GetFullName()
    local mine = kind and names[kind] or {}
    if kind then names[kind] = mine end
    if mine[key] then return mine[key] end
    local look = calm(function(p)
        local name = p:GetFName():ToString()
        if clean(name) == key then mine[key] = name end
    end)
    if kind then
        local class = owner:GetClass()
        while there(class) and not mine[key] do
            class:ForEachProperty(look)
            class = class:GetSuperStruct()
        end
    else
        owner:ForEachProperty(look)
    end
    return mine[key] or key
end
local function entry(map, key, act)
    local found
    map:ForEach(calm(function(k, v)
        if found == nil and keyText(k) == key then
            found = v:get()
            if act then act(v) end
        end
    end))
    return found
end
local function call(owner, name, args)
    local what = need(owner)[name]
    if kindOf(what) ~= "UFunction" and type(what) ~= "function" then fail("The game has no " .. name) end
    local given = {}
    for i = 1, #args do given[i] = part(args[i]) end
    return what(owner, table.unpack(given, 1, #args))
end
local function step(owner, key)
    need(owner)
    if isList(key) then
        if key[1] == "()" then return call(owner, key[2], { table.unpack(key, 3) }) end
        if key[1] == "[]" then return entry(owner, tostring(part(key[2]))) end
        key = part(key)
    end
    if type(key) == "number" then
        -- Reading behind the end of a list would make it longer.
        if key < 0 or key >= #owner then return nil end
        return owner[math.tointeger(key) + 1]
    end
    if key:sub(-2) == "()" then return call(owner, key:sub(1, -3), {}) end
    return owner[nameIn(owner, key)]
end
function get(p)
    local first, from = p[1], 2
    if first == "name" then return FName(p[2]) elseif first == "text" then return FText(p[2]) end
    if first == "sum" then return part(p[2]) + part(p[3]) end
    local now = first
    if isList(first) then now = get(first)
    elseif first == "lib" then now = StaticFindObject("/Script/Engine.Default__" .. p[2]) from = 3
    elseif first == "asset" then
        now = StaticFindObject(p[2])
        if not there(now) then
            LoadAsset((p[2]:gsub("%.[^.]*$", "")))
            now = StaticFindObject(p[2])
        end
        from = 3
    elseif type(first) == "string" then now = root(first) end
    for i = from, #p do now = step(now, p[i]) end
    return now
end
--- What to pass on: the value of a path, and everything else as it is.
function part(one)
    if isList(one) then return get(one) end
    if type(one) ~= "table" then return one end
    local made = {}
    for key, inner in pairs(one) do made[key] = part(inner) end
    return made
end
local function set(p, value)
    local owner, key = need(get(A{ table.unpack(p, 1, #p - 1) })), p[#p]
    if isList(key) and key[1] == "[]" then
        if entry(owner, tostring(part(key[2])), function(v) v:set(value) end) == nil then fail(GONE) end
        return
    end
    key = part(key)
    if type(key) == "number" then
        if key < 0 or key >= #owner then fail(GONE) end
        key = math.tointeger(key) + 1
    else
        key = nameIn(owner, key)
    end
    local kind = kindOf(owner[key])
    if kind == "FName" then value = FName(value) elseif kind == "FText" then value = FText(value) end
    owner[key] = value
end
--- What stands at a path, or nil when it is not there.
local function read(p, other)
    local good, now = pcall(get, p)
    if good then now = plain(now) end
    if not good or now == nil then return other end
    return now
end
--- A typed value as the same kind as the one before.
local function like(old, value)
    if type(old) == "number" then
        local n = tonumber(value)
        if not n or n ~= n or n == math.huge or n == -math.huge then fail("Type a number.") end
        if math.type(old) == "integer" then return math.tointeger(n) or math.floor(n + 0.5) end
        return n + 0.0
    end
    if type(old) == "boolean" then return value == true or value == "true" end
    return tostring(value)
end
local function shown(value)
    if value == nil then return "-" end
    if type(value) == "boolean" then return value and "On" or "Off" end
    if type(value) == "number" then return encode(math.floor(value * 1000 + 0.5) / 1000) end
    value = value:gsub("%s+", " ")
    local cut = utf8.len(value) and utf8.offset(value, 61)
    return cut and value:sub(1, cut - 1) .. "..." or value
end

--- A name as a person would write it: "bIsInHideout" becomes "Is In Hideout", and "ResearchPoints_4_18C9..." "Research Points".
local function pretty(name)
    name = clean(name):gsub("^b(%u)", "%1"):gsub("_", " "):gsub("(%l)(%u)", "%1 %2"):gsub("(%u)(%u%l)", "%1 %2")
    return trim(name)
end
local function nameOf(p)
    local last = p[#p]
    if isList(last) then return pretty(tostring(last[2]):match("[^.]+$") or tostring(last[2])) end
    if type(last) == "number" then return nameOf(A{ table.unpack(p, 1, #p - 1) }) .. " " .. encode(last + 1) end
    return pretty(tostring(last))
end
local function where(p)
    local parts = {}
    for i, one in ipairs(p) do parts[i] = isList(one) and tostring(one[2]) or type(one) == "string" and clean(one) or encode(one) end
    return table.concat(parts, ".")
end

-- What the panel can do ----------------------------------------------------------------------------

local tab, note, query, filter, most = "", "", "", "", 100
local undo, locks, found, editors, values, presets, running = {}, {}, {}, A{}, A{}, A{}, {}
local rules, place, dirty, wanted = { speed = 1, own = 1 }, nil, false, nil
local repairs, refused, agreed, lastWorld = A{}, {}, {}, nil

local function remember(back, said)
    undo[#undo + 1] = { back, said }
    if #undo > 50 then table.remove(undo, 1) end
end
--- "$0" in a step stands for the thing it is done with.
local function fill(one, own)
    if type(one) == "table" then
        local made = isList(one) and A{} or {}
        for key, inner in pairs(one) do made[key] = fill(inner, own) end
        return made
    end
    local n = own and type(one) == "string" and one:match("^%$(%d)$")
    return n and own[tonumber(n) + 1] or one
end
local function bring(p, value, how)
    local lock = locks[encode(p)]
    if lock then lock.value = value end
    if how.with then get(fill(how.with, { value })) else set(p, value) end
    for _, one in ipairs(list(how.also)) do set(one, value) end
end
local function change(p, value, how)
    local old, label = read(p, how.empty), how.label or nameOf(p)
    if old == nil then fail(GONE) end
    value = like(old, value)
    if type(value) == "number" then
        if how.low then value = math.max(value, math.min(how.low, old)) end
        if how.high then value = math.min(value, math.max(how.high, old)) end
    end
    if value ~= old then
        bring(p, value, how)
        remember(function() bring(p, old, how) end, label .. " is back to " .. shown(old))
    end
    note = label .. " is now " .. shown(read(p, value))
end

--- A question of an editor file: ["is", a, "<", b], ["not", ...], ["all", ...], ["any", ...], or a path that is on, above 0 or there.
local function yes(what)
    if not isList(what) then return not not what end
    if what[1] == "not" then return not yes(what[2]) end
    if what[1] == "all" then
        for i = 2, #what do if not yes(what[i]) then return false end end
        return true
    end
    if what[1] == "any" then
        for i = 2, #what do if yes(what[i]) then return true end end
        return false
    end
    if what[1] == "is" then
        local ok1, a = pcall(part, what[2])
        local ok2, b = pcall(part, what[4])
        a, b = ok1 and plain(a) or nil, ok2 and plain(b) or nil
        if what[3] == "!" then return a ~= b elseif what[3] == "=" then return a == b end
        if a == nil or b == nil then return false end
        if what[3] == "<" then return a < b end
        return a > b
    end
    local good, now = pcall(get, what)
    if not good then return false end
    if type(now) == "number" then return now > 0 end
    if type(now) == "boolean" then return now end
    return there(now)
end
--- Everything in a list or a map, or with ["every", "Class"] all of one kind.
local function things(p)
    local all = {}
    if p[1] == "every" then
        for _, one in ipairs(FindAllOf(p[2]) or {}) do if there(one) then all[#all + 1] = one end end
        return all
    end
    local from = need(get(p))
    if kindOf(from) == "TMap" then from:ForEach(calm(function(_, v) all[#all + 1] = v:get() end))
    else for i = 1, #from do all[i] = from[i] end end
    return all
end
local function steps(all, own, old)
    for _, one in ipairs(all) do
        if one[1] == "if" or one[1] == "unless" then steps(list(one[yes(fill(one[2], own)) == (one[1] == "if") and 3 or 4]), own, old)
        -- The inner steps are filled for each thing, so they are taken as they were.
        elseif one[1] == "each" then for _, thing in ipairs(things(fill(one[2], own))) do steps(one[3], with(own, thing), old) end
        else
            local now = fill(one, own)
            if now[1] == "set" then
                local to, was = part(now[3]), read(now[2])
                if old and not own and was ~= nil and not old[encode(now[2])] then old[encode(now[2])] = { now[2], was } end
                if plain(to) == nil or was ~= plain(to) then set(now[2], to) end
            else
                get(now)
            end
        end
    end
end
local function perform(item, all, old)
    if item.each then for _, thing in ipairs(things(item.each)) do steps(all, A{ thing }, old) end
    else steps(all, nil, old) end
end
local function keepPerform(item, all, old)
    if item.each then for _, thing in ipairs(things(item.each)) do pcall(steps, all, A{ thing }, old) end
    else for _, one in ipairs(all) do pcall(steps, A{ one }, nil, old) end end
end
local function usePreset(preset)
    local old = {}
    for _, pair in ipairs(list(preset.set)) do
        local now = read(pair[1])
        if now ~= nil then
            old[#old + 1] = { pair[1], now }
            set(pair[1], like(now, pair[2]))
        end
    end
    if #old == 0 then fail("None of these values are there right now.") end
    remember(function() for _, one in ipairs(old) do set(one[1], one[2]) end end, preset.name .. " is undone")
    note = preset.name .. ": set " .. #old .. " of " .. #preset.set .. " values"
end
local function release(label)
    local cur = running[label]
    if not cur then return end
    local old, stop = cur.old, cur.item.stop
    running[label] = nil
    if stop then for _, one in ipairs(stop) do pcall(steps, A{ one }) end end
    for _, one in pairs(old or {}) do
        local good, e = pcall(set, one[1], one[2])
        if not good then log(e) end
    end
end

local function player() return root("player") or fail("Nobody is there to play right now. Load a save first.") end
local function move(to)
    if player():K2_SetActorLocation(to, false, {}, true) == false then fail("The game did not allow that here.") end
end
local function slow(n) StaticFindObject("/Script/Engine.Default__GameplayStatics"):SetGlobalTimeDilation(root("world"), n) end
local function fly(on)
    local one = player()
    one:SetActorEnableCollision(not on)
    local walk = one.CharacterMovement
    if not there(walk) then return end
    walk.bCheatFlying = on
    walk:SetMovementMode(on and 5 or 3, 0)
end

--- Buttons of the pages that every game has.
local OWN = {
    speed = function(n) slow(n) rules.speed = n note = "Speed of the game: " .. n end,
    own = function(n) player().CustomTimeDilation = n rules.own = n note = "Your own speed: " .. n end,
    here = function()
        local at = player():K2_GetActorLocation()
        place = { X = at.X, Y = at.Y, Z = at.Z }
        note = "Remembered, until you close the game"
    end,
    there = function()
        if not place then fail("Remember a place first.") end
        move(place)
        note = "Back at the place you remembered"
    end,
    up = function(n)
        local at = player():K2_GetActorLocation()
        move({ X = at.X, Y = at.Y, Z = at.Z + n * 100 })
        note = ""
    end,
    rule = function(name, label)
        if name == "fly" then fly(not rules.fly) elseif rules.safe then player().bCanBeDamaged = true end
        rules[name] = not rules[name]
        note = label .. (rules[name] and ": on, until you turn it off or close the game" or ": off")
    end,
    again = function() wanted = nil end,
}

local search, saveRepairs
local function act(does)
    local what, p = does[1], does[2]
    if what == "tab" then tab, filter, most, wanted = p, "", 100, nil
    elseif what == "find" then filter, most = trim(p):lower(), 100
    elseif what == "more" then most = most + 120
    elseif what == "own" then OWN[p](table.unpack(does, 3))
    elseif what == "search" then search(p)
    elseif what == "within" then search(p, found)
    elseif what == "set" then change(p, does[4], does[3])
    elseif what == "add" then change(p, (read(p, does[4].empty) or fail(GONE)) + does[3], does[4])
    elseif what == "flip" then change(p, not read(p, does[3].empty), does[3])
    elseif what == "lock" then
        local key, now = encode(p), read(p)
        if locks[key] then
            locks[key] = nil
            note = does[3] .. " is unlocked"
            return
        end
        if now == nil then fail(does[3] .. " is not there right now.") end
        locks[key] = { path = p, value = now }
        note = does[3] .. " stays at " .. shown(now) .. " until you unlock it or close the game"
    elseif what == "undo" then
        local last = table.remove(undo)
        if last then last[1]() note = last[2] end
    elseif what == "pin" then
        values[#values + 1] = { label = nameOf(p), path = p }
        dirty, note = true, "Saved. You find it under My values."
    elseif what == "unpin" then
        for i = #values, 1, -1 do if encode(values[i].path) == encode(p) then table.remove(values, i) end end
        dirty, note = true, "Removed from My values"
    elseif what == "add_preset" then
        local now = A{}
        for _, one in ipairs(values) do if read(one.path) ~= nil then now[#now + 1] = A{ one.path, read(one.path) } end end
        presets[#presets + 1] = { name = trim(p) ~= "" and trim(p) or "Preset", set = now }
        dirty, note = true, "Added: " .. presets[#presets].name
    elseif what == "drop_preset" then
        table.remove(presets, math.tointeger(p) + 1)
        dirty = true
    elseif what == "preset" then usePreset(p)
    elseif what == "keep" then
        local lasting = p.on ~= nil
        if running[p.label] then
            release(p.label)
            note = p.label .. ": off"
        else
            running[p.label] = { item = p, old = p.undo and {} or nil, next = 0 }
            note = lasting and (p.label .. ": on") or (p.label .. ": on, until you turn it off or close the game")
        end
        if lasting then
            refused[p.label] = not running[p.label] or nil
            agreed[p.label] = running[p.label] and true or nil
            saveRepairs()
        end
    elseif what == "do" then
        if #list(p.set) > 0 then usePreset({ name = does[3] .. ": " .. p.label, set = p.set }) return end
        perform(p, list(p["do"]))
        note = does[3] .. ": " .. p.label
    else fail("Unknown: " .. tostring(what)) end
end

-- Searching ----------------------------------------------------------------------------------------

--- What the engine and the usual additions to it bring along says nothing about the game.
local ENGINE = {}
for name in ("Engine CoreUObject UMG AIModule EnhancedInput InputCore NavigationSystem SlateCore Slate Niagara GameplayTasks MoviePlayer MovieScene LevelSequence Water AudioMixer AudioExtensions Paper2D PhysicsCore Landscape DeveloperSettings OnlineSubsystem OnlineSubsystemUtils ReplicationGraph MetasoundEngine PCG StateTreeModule SmartObjectsModule ModelViewViewModel CommonUI CommonInput"):gmatch("%S+") do ENGINE[name] = true end
--- What UE4SS can read. The error that comes for another kind can stop it for good.
local KINDS = {}
for name in ("Bool Byte Enum Int Int8 Int16 Int64 UInt16 UInt32 UInt64 Float Double Name Str Text Struct Array Map Object"):gmatch("%S+") do KINDS[name .. "Property"] = true end
local function foreign(class)
    local home = class:GetFullName():match("/Script/([^.]+)%.")
    return home and ENGINE[home]
end

--- Everything of the game with a value, as { path, value }: of the player first, then of the game's own parts.
local function everything()
    local all, seen, ends, level = {}, {}, os.clock() + 1.5, {}
    local function add(p, thing)
        if not there(thing) or seen[thing:GetAddress()] then return end
        seen[thing:GetAddress()] = true
        level[#level + 1] = { p, thing }
    end
    for _, name in ipairs({ "player", "game", "controller" }) do add(A{ name }, root(name)) end
    if root("controller") then add(A{ "controller", "PlayerState" }, root("controller").PlayerState) end
    for _, class in ipairs({ "GameStateBase", "GameModeBase", "SaveGame", "GameInstanceSubsystem", "WorldSubsystem", "LocalPlayerSubsystem" }) do
        for _, one in ipairs(FindAllOf(class) or {}) do
            if there(one) and not foreign(one:GetClass()) then
                local name = one:GetClass():GetFName():ToString()
                local first = root(name)
                if first and first:GetAddress() == one:GetAddress() then add(A{ name }, one) end
            end
        end
    end
    local take
    local function members(p, from, deep, deeper)
        return function(property)
            pcall(function()
                local name = property:GetFName():ToString()
                if KINDS[property:GetClass():GetFName():ToString()] and not name:find("^UberGraph") and not name:find("^cached") then take(with(p, clean(name)), from[name], deep, deeper) end
            end)
        end
    end
    function take(p, v, deep, deeper)
        local simple, kind = plain(v), kindOf(v)
        if simple ~= nil then all[#all + 1] = { p, simple } return end
        if deep > 5 or os.clock() > ends then return end
        if kind == "UScriptStruct" then v:ForEachProperty(members(p, v, deep + 1, deeper))
        elseif kind == "TArray" then for i = 1, math.min(#v, 200) do take(with(p, i - 1), v[i], deep + 1, deeper) end
        elseif kind == "TMap" then
            local n = 0
            v:ForEach(calm(function(k, one)
                n = n + 1
                local key = n < 300 and keyText(k)
                if key then take(with(p, A{ "[]", key }), one:get(), deep + 1, deeper) end
            end))
        elseif isObject(v) and there(v) and #p < 5 then
            -- Parts that belong to it, but no files of the game, nobody else in the world, and nothing that only has to do with looks.
            local full = v:GetFullName()
            local fits = full:find(":", 1, true) or full:find("/Engine/Transient", 1, true)
            for _, other in ipairs({ "Engine.Actor", "UMG.Visual", "CoreUObject.Class", "Engine.AnimInstance", "Engine.MaterialInterface", "Engine.Texture" }) do fits = fits and not v:IsA("/Script/" .. other) end
            if fits then deeper[#deeper + 1] = { p, v } end
        end
    end
    while #level > 0 and os.clock() < ends do
        local now, deeper = level, {}
        level = {}
        for _, one in ipairs(now) do
            local class = one[2]:GetClass()
            while there(class) and not foreign(class) and os.clock() < ends do
                class:ForEachProperty(members(one[1], one[2], 0, deeper))
                class = class:GetSuperStruct()
            end
        end
        for _, one in ipairs(deeper) do add(one[1], one[2]) end
    end
    return all
end
function search(what, within)
    query = trim(what)
    if query == "" then found = {} return end
    local rows, number, words, all = {}, tonumber((query:gsub(",", ""))), {}, {}
    for word in query:lower():gmatch("%S+") do words[#words + 1] = word end
    if within then for i, p in ipairs(within) do all[i] = { p, read(p) } end else all = everything() end
    for i, one in ipairs(all) do
        local p, now, score = one[1], one[2], nil
        if number then
            if type(now) == "number" then score = now == number and 0 or (math.floor(now) == number or math.floor(now + 0.5) == number) and 1 or nil end
        elseif now ~= nil then
            local name, fits = nameOf(p):lower(), true
            local long = name .. " " .. where(p):lower()
            for _, word in ipairs(words) do fits = fits and long:find(word, 1, true) end
            if fits then score = name == table.concat(words, " ") and 0 or name:find(words[1], 1, true) and 1 or 2
            elseif type(now) == "string" and now:lower():find(query:lower(), 1, true) then score = 3 end
        end
        if score then rows[#rows + 1] = { score * 1000000 + i, p } end
    end
    table.sort(rows, function(a, b) return a[1] < b[1] end)
    found = {}
    for i = 1, math.min(#rows, 2000) do found[i] = rows[i][2] end
end

-- What the panel shows -----------------------------------------------------------------------------

local function button(label, does, on, ask) return { label = label, ["do"] = does, on = not not on, off = false, ask = ask } end
local function row(label, sub, more)
    local made = { label = label, sub = sub or "", value = "", buttons = A{}, cells = A{}, kind = "" }
    for key, one in pairs(more or {}) do made[key] = one end
    return made
end
local function valueRow(label, p, sub, item, extra)
    local now, how, buttons, locked = read(p, item.empty), { label = label }, A{}, locks[encode(p)] ~= nil
    if now == nil then return row(label, sub ~= "" and sub or "Not there right now", { value = "-", buttons = extra }) end
    for _, key in ipairs({ "low", "high", "empty", "with", "also" }) do how[key] = item[key] end
    if type(now) == "boolean" then buttons[1] = button(shown(now), A{ "flip", p, how }, now)
    elseif type(now) == "number" then for i, n in ipairs(list(item.add)) do buttons[i] = button((n > 0 and "+" or "") .. shown(n), A{ "add", p, n, how }) end end
    buttons[#buttons + 1] = button(locked and "Locked" or "Lock", A{ "lock", p, label }, locked)
    for _, one in ipairs(extra or {}) do buttons[#buttons + 1] = one end
    if type(now) == "boolean" then return row(label, sub, { buttons = buttons }) end
    return row(label, sub, { value = shown(now), buttons = buttons, entry = A{ A{ "set", p, how }, type(now) == "number" and encode(now) or now, type(now) == "string" and "text" or "number" } })
end
local function rule(label, name, sub) return row(label, sub, { buttons = A{ button(rules[name] and "On" or "Off", A{ "own", "rule", name, label }, rules[name]) } }) end
local function choice(name, numbers)
    local buttons = A{}
    for i, n in ipairs(numbers) do buttons[i] = button(n .. "x", A{ "own", name, n }, rules[name] == n) end
    return buttons
end
--- Rows with a search box on top, some at a time.
local function many(all, make)
    local rows, left = A{ row("Find", "Type a part of the name", { entry = A{ A{ "find" }, filter, "text" } }) }, 0
    for _, one in ipairs(all) do
        if filter == "" or ((one.label or "") .. " " .. (one.about or "")):lower():find(filter, 1, true) then
            if #rows <= most then rows[#rows + 1] = make(one) else left = left + 1 end
        end
    end
    if left > 0 then rows[#rows + 1] = row(left .. " more", "Or type a part of the name above", { buttons = A{ button("Show more", A{ "more" }) } }) end
    if #rows == 1 then rows[2] = row(filter ~= "" and "Nothing found" or "Nothing here right now", "", { kind = "dim" }) end
    return rows
end
local function preview(preset)
    local parts = {}
    for i = 1, math.min(#list(preset.set), 6) do parts[i] = shown(preset.set[i][2]) end
    return table.concat(parts, ", ")
end
local function saved(p)
    for _, one in ipairs(values) do if encode(one.path) == encode(p) then return true end end
end

local WORDS = {}
for word in ("money gold cash coin coins credit credits currency point points health hp stamina energy mana hunger thirst food oxygen exp xp level skill ammo affection friendship relation trust love reputation charm score day days hour"):gmatch("%S+") do WORDS[word] = true end
local function usual()
    local all = {}
    for _, one in ipairs(everything()) do
        local fits = false
        for word in nameOf(one[1]):lower():gmatch("%a+") do fits = fits or WORDS[word] end
        if fits and type(one[2]) == "number" then all[#all + 1] = { label = nameOf(one[1]), about = where(one[1]), path = one[1] } end
    end
    return all
end

-- Voices --------------------------------------------------------------------------------------------
--
-- The app reads aloud what is said. The texts on the screen are watched for it, in the same way as in Unity's games
-- (Connector.cs): the name of a text tells that it is a talk, or that it is typed, or that one sentence follows the other.

local hear, speech, said, spoken = false, A{}, {}, {}  -- spoken: the user's word, a place and whether it is read aloud
local listen, unsaid
do
    local function words(all)
        local list = {}
        for word in all:gmatch("%S+") do list[#list + 1] = word end
        return function(name)
            name = name:lower()
            for _, word in ipairs(list) do if name:find(word, 1, true) then return true end end
            return false
        end
    end
    local talking = words("dialog subtitle speech bubble talk conversation narrat caption sentence monolog thought says saytext storytext textbox messagetext linetext")
    local other = words("menu option setting button btn tooltip hint tutorial help credit version shop store inventor item quest objective mission stats score hud control debug loading title header warning disclaimer toggle slider dropdown save slot notif achiev input description email letter phone console")
    local naming = words("name speaker actor whois character")
    -- A big game has more than a thousand texts, and every question to the engine takes a hundredth of a millisecond. So only
    -- those in front are looked at all the time: the ones called a talk, and what has just changed. The others take turns.
    local seen, front, others, turn, from = {}, {}, {}, 0, 0
    local raw, fresh, at, gathered, speaking = nil, {}, 0, -9, nil

    --- The widget of the game that a text or a part of the screen stands in.
    local function home(one)
        local tree = one:GetOuter()
        local up = there(tree) and tree:GetOuter()
        return there(up) and up:GetClass():GetFullName():find("^WidgetBlueprintGeneratedClass") and up or nil
    end
    local function visible(one)
        for _ = 1, 40 do
            if not one:IsVisible() then return false end
            local up = one:GetParent()
            if not there(up) then up = home(one) end
            if not up then return true end
            one = up
        end
        return false
    end
    local function textOf(one)
        local good, text = pcall(function() return (one.rich and one.thing.Text or one.thing:GetText()):ToString() end)
        return good and text or ""
    end
    local function letters(text) return (text:gsub("%d", "")) end
    local function aloud(one)
        if spoken[one.place] ~= nil then return spoken[one.place] end
        if other(one.own) or naming(one.own) and not talking(one.own) then return false end
        return talking(one.place) or not other(one.place) and (one.typed or one.n > 2) or false
    end
    --- All texts of the game, a part in every picture. It says so when it has just asked for them, which takes long enough.
    local function gather()
        if not raw then
            if os.clock() < gathered then return false end
            local start = os.clock()
            raw, fresh = {}, {}
            for _, class in ipairs({ "TextBlock", "RichTextBlock" }) do
                for _, thing in ipairs(FindAllOf(class) or {}) do raw[#raw + 1] = { thing, class == "RichTextBlock" } end
            end
            at = #raw
            gathered = os.clock() + math.max(4, 200 * (os.clock() - start))  -- the more there is, the less often
            return true
        end
        local new = 0
        for _ = 1, 150 do
            if at < 1 or new > 14 then break end
            local thing, rich = raw[at][1], raw[at][2]
            at = at - 1
            if there(thing) then
                local key = thing:GetAddress()
                local one = seen[key]
                if not one then
                    new = new + 1
                    local up = home(thing)
                    local own = thing:GetFName():ToString():gsub("%d", "")
                    local place = up and up:GetClass():GetFName():ToString():gsub("%d", ""):gsub("_C$", "") .. "/" .. own
                    one = { own = own, place = place, up = up and up:GetAddress(), rich = rich, text = "", lines = {}, n = 0, at = 0 }
                end
                one.thing, fresh[key] = thing, one
            end
        end
        if at < 1 then
            seen, raw, front, others = fresh, nil, {}, {}
            for _, one in pairs(seen) do if one.place then
                if aloud(one) or os.clock() < one.at + 5 then front[#front + 1] = one else others[#others + 1] = one end
            end end
        end
    end
    --- "Name: text", or the short text beside it that is called a name. Of two such names it is the one with the more similar name.
    local function speaker(one, text)
        local start, rest = text:match("^%s*(%u[%w .'-]+):%s+(%S.*)$")
        if start and #start < 24 then return start, rest end
        local who, most = "", -1
        for _, near in pairs(seen) do
            if near ~= one and near.up == one.up and naming(near.own) and there(near.thing) then
                local name, same = trim(textOf(near):gsub("<[^>]*>", "")):gsub(":$", ""), 0
                while same < #near.own and near.own:byte(same + 1) == one.own:byte(same + 1) do same = same + 1 end
                if same > most and #name > 0 and #name < 29 and name:find("^[%a\128-\255]") and visible(near.thing) then who, most = name, same end
            end
        end
        return who, text
    end
    local function say(text, who) speech[#speech + 1] = { text = text, who = who, name = who, spoken = false } end

    local function look(one)
        local good = there(one.thing) and one.thing:IsVisible()
        local text = good and textOf(one) or ""
        local _, spaces = text:gsub("%s+", "")
        -- Shorter ones are mostly names of buttons. One that is still being typed changes until it is all there.
        if text == "" or spaces < 3 and not (#text > 1 and aloud(one)) or (one.text ~= text or one == speaking) and not visible(one.thing) then
            one.text = ""
        elseif one.text ~= text then
            if one.text ~= "" and #text > #one.text and text:sub(1, #one.text) == one.text then one.typed = true end
            one.text, one.stays, one.at = text, false, os.clock()
            return true
        elseif not one.stays and os.clock() > one.at + (one.typed and 0.7 or 0.15) then  -- typing often rests at a comma
            one.stays = true
            if one.n < 3 and not one.lines[letters(text)] then one.lines[letters(text)], one.n = true, one.n + 1 end
            local on, who = aloud(one), ""
            if on then
                who, text = speaker(one, text)
                speaking = one
                say(text, who)
            end
            local last, known = said[#said], false
            for _, line in ipairs(said) do known = known or letters(line.text) == letters(text) end
            if on and (not last or last.text ~= text) or not on and not known then
                said[#said + 1] = { text = text, who = who, place = one.place, on = on }
                if #said > 100 then table.remove(said, 1) end
            end
        end
    end
    function listen()
        if gather() then return end
        for _ = 1, math.min(#front, 8) do
            turn = turn % #front + 1
            look(front[turn])
        end
        for _ = 1, math.min(#others, 4) do
            from = from % #others + 1
            local one = others[from]
            if look(one) then
                table.remove(others, from)
                front[#front + 1] = one
            end
        end
        -- The talk is gone from the screen, so its voice stops.
        if speaking and speaking.text == "" then
            speaking = nil
            say("", "")
        end
    end
    --- What stands on the screen is read once more.
    function unsaid() for _, one in pairs(seen) do one.stays = false end end
end
function OWN.hear(text, who) speech[#speech + 1] = { text = text, who = who, name = "", again = true } end
function OWN.read(place, on) spoken[place], dirty = on, true end

local PAGES = {
    { "values", "Values", function()
        wanted = wanted or usual()
        local rows = many(wanted, function(one) return valueRow(one.label, one.path, one.about, { add = A{ 10 } }) end)
        table.insert(rows, 1, row("Values that games often have", "What you miss here, you find with Search.", { buttons = A{ button("Look again", A{ "own", "again" }) } }))
        return rows
    end },
    { "world", "World", function()
        local function movement(label, name, sub, n) return valueRow(label, A{ "player", "CharacterMovement", name }, sub, { low = 0, high = 100000, add = A{ n } }) end
        return A{
            row("Speed of the game", "Everything gets faster or slower", { buttons = choice("speed", { 0.5, 1, 2, 3, 5 }) }),
            row("Your own speed", "Only you", { buttons = choice("own", { 1, 1.5, 2, 3 }) }),
            movement("Walking speed", "MaxWalkSpeed", "Lock it when the game changes it back", 200),
            movement("Height of a jump", "JumpZVelocity", "", 200),
            movement("Weight", "GravityScale", "Less than 1: you fall slowly", 0.5),
            rule("Nothing can hurt you", "safe", "Works in most games, but not in all"),
            rule("Fly through everything", "fly", "Turn it off above the ground, not inside a wall"),
            row("Move", "To get out when you are stuck", { buttons = A{ button("3 m up", A{ "own", "up", 3 }), button("20 m up", A{ "own", "up", 20 }), button("3 m down", A{ "own", "up", -3 }) } }),
            row("Place", place and "One is remembered" or "Remember where you are now, and come back later", { buttons = A{ button("Remember", A{ "own", "here" }), button("Go back there", A{ "own", "there" }) } }),
        }
    end },
    { "search", "Search", function()
        local rows = A{ row("Search", "A name such as money, or the number you see in the game", { value = query, entry = A{ A{ "search" }, query, "text" } }) }
        if #found > 0 then rows[2] = row(#found .. " found", "Too many? Change the value in the game, then search these for its new number.", { value = "Search these", entry = A{ A{ "within" }, "", "text" } })
        elseif query ~= "" then rows[2] = row("Nothing found", "The game may use another word for it. Try the number itself.", { kind = "dim" }) end
        for i = 1, math.min(#found, 60) do
            local p, have = found[i], saved(found[i])
            rows[#rows + 1] = valueRow(nameOf(p), p, where(p), {}, A{ button(have and "Saved" or "Save", A{ have and "unpin" or "pin", p }, have) })
        end
        if #found > 60 then rows[#rows + 1] = row(#found - 60 .. " more. Type more letters to see them.", "", { kind = "dim" }) end
        return rows
    end },
    { "mine", "My values", function()
        if #values == 0 then return A{ row("Nothing saved yet", "Search for a value and tap Save to keep it here.", { kind = "dim" }) } end
        local rows = A{}
        for i, one in ipairs(values) do rows[i] = valueRow(one.label, one.path, where(one.path), {}, A{ button("Remove", A{ "unpin", one.path }) }) end
        rows[#rows + 1] = row("Presets", "A preset is all the values above, as they are now. Tap one later to set them again.", { kind = "head" })
        for i, one in ipairs(presets) do rows[#rows + 1] = row(one.name, preview(one), { buttons = A{ button("Use", A{ "preset", one }), button("Delete", A{ "drop_preset", i - 1 }, false, "Delete the preset " .. one.name .. "?") } }) end
        rows[#rows + 1] = row("New preset", "Give it a name", { value = "Add", entry = A{ A{ "add_preset" }, "", "text" } })
        return rows
    end },
    { "back", "Back", function()
        local rows = A{ row("You can read the lines again here. This game cannot go back to them.", "", { kind = "dim" }) }
        for i = #said, math.max(1, #said - 59), -1 do
            local line, on = said[i], spoken[said[i].place]
            if on == nil then on = line.on end
            local named = line.who ~= ""
            rows[#rows + 1] = row(named and line.who or line.text, named and line.text or "", { buttons = A{
                button(on and "Never read this" or "Read this aloud", A{ "own", "read", line.place, not on }), button("Hear", A{ "own", "hear", line.text, line.who }) } })
        end
        if #said == 0 then rows[2] = row("Nothing has been said yet", "", { kind = "dim" }) end
        return rows
    end },
}

--- A page of an editor that was made for this game.
local function imported(editor, page)
    local rows = A{}
    if page < 0 then
        for i, one in ipairs(list(editor.presets)) do rows[i] = row(one.name, preview(one), { buttons = A{ button("Use", A{ "preset", one }) } }) end
        return rows
    end
    local function make(item)
        local about = item.about or ""
        if item.keep then return row(item.label, about, { buttons = A{ button(running[item.label] and "On" or "Off", A{ "keep", item }, running[item.label]) } }) end
        if item.path then return valueRow(item.label, item.path, about, item) end
        local buttons = A{}
        for i, one in ipairs(list(item.buttons)) do buttons[i] = button(one.label, A{ "do", one, item.label }, one.on and yes(one.on), one.ask) end
        return row(item.label, about, { kind = item.kind or "", value = item.value and shown(read(item.value)) or "", buttons = buttons })
    end
    local one, items = editor.pages[page + 1], A{}
    for _, item in ipairs(list(one.values)) do
        if item["if"] == nil or yes(item["if"]) then items[#items + 1] = item end
    end
    if one.find then return many(items, make) end
    for i, item in ipairs(items) do rows[i] = make(item) end
    return rows
end

local function panel(does)
    if #list(does) > 0 then
        note = ""
        local good, e = pcall(act, does)
        if not good then log(e) note = tostring(e) end
    end
    local tabs, rows, have = A{}, nil, false
    local function name(key, title)
        have = have or key == tab
        tabs[#tabs + 1] = A{ key, title }
    end
    for n, editor in ipairs(editors) do
        for m, page in ipairs(list(editor.pages)) do name("i:" .. n .. ":" .. m - 1, page.title) end
        if #list(editor.presets) > 0 then name("i:" .. n .. ":-1", editor.name .. ": presets") end
    end
    for _, page in ipairs(PAGES) do if page[1] ~= "back" or hear then name(page[1], page[2]) end end
    if not have then tab = tabs[1][1] end
    for _, one in ipairs(tabs) do one[3] = one[1] == tab end
    local good, e = pcall(function()
        local n, m = tab:match("^i:(%d+):(-?%d+)$")
        if not root("game") then rows = A{ row("The game is still loading", "", { kind = "dim" }) }
        elseif n then rows = imported(editors[tonumber(n)], tonumber(m))
        else for _, page in ipairs(PAGES) do if page[1] == tab then rows = page[3]() end end end
    end)
    if not good then
        log(e)
        rows = A{ row("This page does not work in this version of the game", tostring(e), { kind = "dim" }) }
    end
    return { tabs = tabs, rows = rows, note = note, undo = #undo > 0, close = false }
end

-- Again and again ----------------------------------------------------------------------------------

local source = debug.getinfo(1, "S").source:gsub("^@", ""):gsub("/", "\\")
local repairsPath = (source:match("^(.*\\)") or "") .. "repairs.json"
local function wantedRepair(item)
    if refused[item.label] then return false end
    if agreed[item.label] then return true end
    return item.on == true
end
function saveRepairs()
    pcall(function()
        if #repairs == 0 then os.remove(repairsPath) return end
        local off, yesList = A{}, A{}
        for k in pairs(refused) do off[#off + 1] = k end
        for k in pairs(agreed) do yesList[#yesList + 1] = k end
        local f = io.open(repairsPath, "wb")
        if not f then return end
        f:write(encode({ on = repairs, off = off, yes = yesList }))
        f:close()
    end)
end
local function applyRepairs(now, write)
    local keep = {}
    for _, item in ipairs(now) do keep[item.label] = true end
    for _, old in ipairs(repairs) do if not keep[old.label] then release(old.label) end end
    local news = encode(now) ~= encode(repairs)
    repairs = now
    for _, item in ipairs(now) do
        if wantedRepair(item) and (news or not running[item.label]) then
            local prev = running[item.label] and running[item.label].old
            running[item.label] = { item = item, old = prev or (item.undo and {} or nil), next = 0 }
        end
    end
    if news and write then saveRepairs() end
end
local function beginRepairs(from, write)
    local fixes, seen = A{}, {}
    for _, editor in ipairs(from) do
        for _, page in ipairs(list(editor.pages)) do
            for _, item in ipairs(list(page.values)) do
                if item.keep and item.on ~= nil then
                    if seen[item.label] then fixes[seen[item.label]] = item
                    else fixes[#fixes + 1] = item seen[item.label] = #fixes end
                end
            end
        end
    end
    applyRepairs(fixes, write)
end
pcall(function()
    local f = io.open(repairsPath, "rb")
    if not f then return end
    local saved = decode(f:read("a"))
    f:close()
    for _, k in ipairs(list(saved.off)) do refused[k] = true end
    for _, k in ipairs(list(saved.yes)) do agreed[k] = true end
    applyRepairs(list(saved.on), false)
end)

local about = {
    session = os.time() .. "-" .. math.floor(os.clock() * 1000), connector = VERSION, pid = 0, running = true, ticks = 0,
    folder = source:match("^(.*)\\[^\\]+\\Binaries\\[^\\]+\\") or "", name = "", saves = "", renpy = "Unreal Engine", game = "",
}
local function tick()
    about.ticks = about.ticks + 1
    if about.saves == "" then
        local system = StaticFindObject("/Script/Engine.Default__KismetSystemLibrary")
        about.saves = system:ConvertToAbsolutePath(system:GetProjectSavedDirectory()):ToString():gsub("/", "\\") .. "SaveGames"
        about.name = system:GetGameName():ToString():gsub("(%l)(%u)", "%1 %2")
        about.renpy = "Unreal Engine " .. UnrealVersion.GetMajor() .. "." .. UnrealVersion.GetMinor()
    end
    local w = root("world")
    local wid = w and w:GetAddress() or nil
    if wid ~= lastWorld then
        lastWorld = wid
        near = {}
        for _, one in pairs(running) do one.next = 0 end
    end
    for _, one in pairs(locks) do
        local now = read(one.path)
        if now ~= nil and now ~= one.value then pcall(set, one.path, one.value) end
    end
    local you = root("player")
    if you and rules.speed ~= 1 then slow(rules.speed) end
    if you and rules.own ~= 1 then you.CustomTimeDilation = rules.own end
    if you and rules.safe then you.bCanBeDamaged = false end
    for _, one in pairs(running) do
        if os.clock() >= one.next then
            one.next = os.clock() + (one.item.every or 0.2)
            pcall(keepPerform, one.item, one.item.keep, one.old)  -- fails where a part of the game is not there
        end
    end
end

-- Talking to the app -------------------------------------------------------------------------------
--
-- All of it happens in the thread of the game, because an error can leave the other one of UE4SS locked for good. The answer
-- is only taken a moment after the report, when it has long been there, so the game does not wait for it.

local pipe, results, asked, mine, told = nil, A{}, false, nil, nil
local nextTry, nextStep, nextTick, nextListen = 0, 0, 0, 0

local function run(command)
    local args = list(command.args)
    local good, value = pcall(function()
        if command.op == "panel" then return panel(args[1]) end
        if command.op == "setup" then
            editors = list(args[1])
            values = list(args[2] and args[2].values)
            presets = list(args[2] and args[2].presets)
            spoken = args[2] and args[2].read or {}
            if #list(args[3]) > 0 and not hear then unsaid() end
            hear = #list(args[3]) > 0
            beginRepairs(editors, true)
        elseif command.op == "again" then unsaid() end
        return true
    end)
    if not good then log(value) end
    return { id = command.id, ok = good, value = good and value or tostring(value) }
end
local function take(n)
    local data = n > 0 and pipe:read(n) or ""
    if not data or #data < n then fail("The app is gone") end
    return data
end
local function report()
    if dirty then mine = decode(encode({ values = values, presets = presets, watch = false, read = spoken })) dirty = false end
    local now = { results = results, speech = speech, mine = mine }
    for key, one in pairs(about) do now[key] = one end
    local body = encode(now)
    results, speech, told, asked = A{}, A{}, mine, true
    pipe:write(string.pack("<i4", #body) .. body)
    pipe:flush()
    nextStep = os.clock() + 0.03
end
local function answer()
    pipe:seek("cur", 0)  -- C wants this between writing and reading, and does not care that a pipe has no places
    local size = string.unpack("<i4", take(4))
    if size < 0 or size > MOST then fail("a message of " .. size .. " bytes") end
    local now = decode(take(size))
    pipe:seek("cur", 0)
    asked = false
    if told == mine then mine = nil end
    for i, command in ipairs(list(now.commands)) do results[i] = run(command) end
    nextStep = #results > 0 and 0 or os.clock() + (tonumber(now.pause) or 0.25)
end

LoopInGameThreadWithDelay(15, function()
    local now = os.clock()
    if now >= nextTick then
        nextTick = now + 0.1
        local good, e = pcall(tick)
        if not good then log(e) end
    end
    if hear and pipe and now >= nextListen then
        local good, e = pcall(listen)
        if not good then log(e) end
        nextListen = now + 0.05
    end
    if not pipe then
        -- The app is not there, was closed, or has not been opened yet.
        if now < nextTry then return end
        nextTry = now + 3
        -- The end of the name is for tests, so that they and a game that is being played do not get mixed up.
        pipe = io.open("\\\\.\\pipe\\renpytools" .. (os.getenv("RENPYTOOLS_PIPE") or ""), "r+b")
        if not pipe then return end
        pipe:setvbuf("no")
        nextStep, asked, results = 0, false, A{}
    end
    if now < nextStep then return end
    local good, e = pcall(asked and answer or report)
    if not good then
        log(e)
        pcall(function() pipe:close() end)
        pipe = nil
    end
end)
