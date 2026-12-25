"""Makes engine-windows-2.0.4.zip, the voice engine that the Windows app downloads, from the
two files sherpa-onnx-v2.0.4-win-{x64,x86}-shared-MT-Release-lib.tar.bz2 that the makers of
sherpa-onnx publish (https://github.com/k2-fsa/sherpa-onnx/releases/tag/v2.0.4).

  python tools/make-pc-engine.py x64.tar.bz2 x86.tar.bz2 engine-windows-2.0.4.zip
"""
import hashlib, os, sys, tarfile, zipfile

KNOWN = {
    "windows-x64": "895a0160132486804490370626028fc97eac9c2fa3fcf6284b838ebbe4d15050",
    "windows-x86": "193e88da25f61d9a0abf7965f59216f74f36e08167f34f0ed3b3afb3793a3a12",
}
texts = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "app", "src", "main", "assets", "third-party-licences.txt")
with zipfile.ZipFile(sys.argv[3], "w", zipfile.ZIP_DEFLATED) as new:
    def add(name, data):
        new.writestr(zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0)), data, zipfile.ZIP_DEFLATED)
    for (folder, sha256), path in zip(KNOWN.items(), sys.argv[1:3]):
        with open(path, "rb") as f:
            assert hashlib.sha256(f.read()).hexdigest() == sha256, path
        with tarfile.open(path) as tar:
            for name in ("onnxruntime.dll", "sherpa-onnx-c-api.dll"):
                add(folder + "/" + name, tar.extractfile(next(i for i in tar.getmembers() if i.name.endswith("/lib/" + name))).read())
    with open(texts, encoding="utf-8") as f:
        add("engine-licences.txt", f.read())
print(os.path.getsize(sys.argv[3]) >> 20, "MB", hashlib.sha256(open(sys.argv[3], "rb").read()).hexdigest())
