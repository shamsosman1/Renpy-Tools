package io.github.shamsosman1.renpytools.test;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.Service;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.graphics.Color;
import android.graphics.PixelFormat;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.provider.Settings;
import android.text.InputType;
import android.util.Log;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;
import android.view.WindowManager;
import android.view.WindowManager.LayoutParams;
import android.view.inputmethod.EditorInfo;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

/**
 * The button over the game, and the panel it opens. Also what keeps this app alive: without a
 * foreground service, Android closes it for lack of memory while a big game loads.
 */
public final class BubbleService extends Service {

    private final Handler handler = new Handler(Looper.getMainLooper());
    private WindowManager windows;
    private TextView bubble;
    private LinearLayout panel;
    private TextView status;
    private TextView note;
    private EditText number;
    private long lastTicks;

    @Override
    public void onCreate() {
        windows = getSystemService(WindowManager.class);
        getSystemService(NotificationManager.class).createNotificationChannel(
                new NotificationChannel("bubble", "Editor button", NotificationManager.IMPORTANCE_LOW));
        Notification notification = new Notification.Builder(this, "bubble")
                .setSmallIcon(android.R.drawable.ic_menu_edit)
                .setContentTitle("Editor button is on")
                .build();
        if (Build.VERSION.SDK_INT >= 34) {
            startForeground(1, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE);
        } else {
            startForeground(1, notification);
        }
        LinkProvider.allow(this);
        if (!Settings.canDrawOverlays(this)) return;
        addBubble();
        buildPanel();
        handler.post(refresh);
    }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        return START_STICKY;
    }

    @Override
    public void onDestroy() {
        handler.removeCallbacks(refresh);
        if (bubble == null) return;
        windows.removeView(bubble);
        if (panel.isAttachedToWindow()) windows.removeView(panel);
    }

    @Override
    public IBinder onBind(Intent intent) {
        return null;
    }

    private void addBubble() {
        bubble = new TextView(this);
        bubble.setText("EDIT");
        bubble.setContentDescription("Open the editor");
        bubble.setTextColor(Color.WHITE);
        bubble.setGravity(Gravity.CENTER);
        GradientDrawable circle = new GradientDrawable();
        circle.setShape(GradientDrawable.OVAL);
        circle.setColor(0xE61F7A4D);
        bubble.setBackground(circle);

        LayoutParams at = new LayoutParams(dp(56), dp(56), LayoutParams.TYPE_APPLICATION_OVERLAY,
                LayoutParams.FLAG_NOT_FOCUSABLE | LayoutParams.FLAG_LAYOUT_NO_LIMITS, PixelFormat.TRANSLUCENT);
        at.gravity = Gravity.TOP | Gravity.START;
        at.x = dp(40);
        at.y = dp(120);
        int slop = ViewConfiguration.get(this).getScaledTouchSlop();
        bubble.setOnClickListener(v -> toggle());
        bubble.setOnTouchListener(new View.OnTouchListener() {
            private float downX, downY;
            private int startX, startY;
            private boolean moved;

            @Override
            public boolean onTouch(View v, MotionEvent e) {
                switch (e.getActionMasked()) {
                    case MotionEvent.ACTION_DOWN:
                        downX = e.getRawX();
                        downY = e.getRawY();
                        startX = at.x;
                        startY = at.y;
                        moved = false;
                        return true;
                    case MotionEvent.ACTION_MOVE:
                        float dx = e.getRawX() - downX, dy = e.getRawY() - downY;
                        if (Math.hypot(dx, dy) > slop) moved = true;
                        if (moved) {
                            at.x = startX + Math.round(dx);
                            at.y = startY + Math.round(dy);
                            windows.updateViewLayout(bubble, at);
                        }
                        return true;
                    case MotionEvent.ACTION_UP:
                        if (!moved) v.performClick();
                        return true;
                }
                return false;
            }
        });
        windows.addView(bubble, at);
    }

    private void buildPanel() {
        panel = new LinearLayout(this);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setPadding(dp(16), dp(12), dp(16), dp(12));
        GradientDrawable box = new GradientDrawable();
        box.setColor(0xF5171B22);
        box.setCornerRadius(dp(12));
        panel.setBackground(box);

        status = text(18);
        number = new EditText(this);
        number.setTextColor(Color.WHITE);
        number.setHintTextColor(0xFFB9BEC6);
        number.setHint("New value");
        number.setSingleLine();
        number.setInputType(InputType.TYPE_CLASS_NUMBER);
        // Without this the keyboard hides the whole game when the phone is sideways.
        number.setImeOptions(EditorInfo.IME_FLAG_NO_EXTRACT_UI | EditorInfo.IME_FLAG_NO_FULLSCREEN | EditorInfo.IME_ACTION_DONE);
        LinearLayout row = new LinearLayout(this);
        row.addView(number, new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1));
        row.addView(button("Set", this::set));
        row.addView(button("Close", this::toggle));
        note = text(14);
        panel.addView(status);
        panel.addView(row);
        panel.addView(note);
    }

    private TextView text(int size) {
        TextView view = new TextView(this);
        view.setTextColor(Color.WHITE);
        view.setTextSize(size);
        return view;
    }

    private Button button(String label, Runnable action) {
        Button view = new Button(this);
        view.setText(label);
        view.setOnClickListener(v -> action.run());
        return view;
    }

    private void toggle() {
        if (panel.isAttachedToWindow()) {
            windows.removeView(panel);
            return;
        }
        LayoutParams at = new LayoutParams(dp(360), LayoutParams.WRAP_CONTENT, LayoutParams.TYPE_APPLICATION_OVERLAY,
                LayoutParams.FLAG_NOT_TOUCH_MODAL, PixelFormat.TRANSLUCENT);
        at.gravity = Gravity.TOP | Gravity.CENTER_HORIZONTAL;
        at.y = dp(12);
        windows.addView(panel, at);
    }

    private void set() {
        Game game = Game.active();
        String typed = number.getText().toString();
        if (game == null || typed.isEmpty() || typed.length() > 9) {
            note.setText(game == null ? "No game is connected." : "Type a number of up to 9 digits.");
            return;
        }
        int value = Integer.parseInt(typed);
        new Thread(() -> {
            String said;
            try {
                said = game.label + " is now " + game.ask("set", game.path, value);
            } catch (Exception e) {
                said = e.getMessage();
            }
            String result = said;
            Log.i("RenpyTools", "bubble: " + result);
            handler.post(() -> note.setText(result));
        }).start();
    }

    /** Shows the live value, and whether the game's own loop is still going. */
    private final Runnable refresh = new Runnable() {
        @Override
        public void run() {
            handler.postDelayed(this, 1000);
            Game game = Game.active();
            if (game == null) {
                status.setText("No game is connected.");
                return;
            }
            long ticks = game.ticks();
            Object value = game.value();
            String line = game.name + "\n" + (value == null ? "Load a game first." : game.label + ": " + value)
                    + "\nGame loop: " + Math.max(0, ticks - lastTicks) + " per second";
            lastTicks = ticks;
            status.setText(line);
            if (panel.isAttachedToWindow()) Log.i("RenpyTools", "panel open: " + line.replace('\n', ' '));
        }
    };

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
