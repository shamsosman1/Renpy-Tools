package io.github.shamsosman1.renpytools;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.ServiceInfo;
import android.content.res.Configuration;
import android.graphics.PixelFormat;
import android.graphics.Point;
import android.graphics.Rect;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.SystemClock;
import android.provider.Settings;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;
import android.view.WindowManager;
import android.view.WindowManager.LayoutParams;
import android.widget.TextView;

/**
 * The button over the game, and the panel it opens. Also what keeps this app alive: without a
 * foreground service, Android closes it for lack of memory while a big game loads.
 */
public final class BubbleService extends Service {

    private static final String STOP = "stop";
    /** With nothing to do for this long, the service ends. A game that connects wakes it again. */
    private static final long IDLE = 10 * 60 * 1000;

    private static volatile boolean on;
    /** The user turned the button off, so games that are open do not bring it back. */
    private static volatile boolean off;
    static volatile boolean panelOpen;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private WindowManager windows;
    private SharedPreferences place;
    private TextView bubble;
    private LayoutParams at;
    private Panel panel;
    private long busy;

    /** For the user's own wish to play. */
    static void start(Context context) {
        off = false;
        context.startForegroundService(new Intent(context, BubbleService.class));
    }

    /** For a game that connects by itself. Android may refuse this in the background, which is fine. */
    static void wake(Context context) {
        if (on || off || !Settings.canDrawOverlays(context)) return;
        on = true;
        new Handler(Looper.getMainLooper()).post(() -> {
            // Android only allows the service from the background while something of ours is on screen.
            WindowManager windows = context.getSystemService(WindowManager.class);
            View dot = new View(context);
            try {
                windows.addView(dot, new LayoutParams(1, 1, LayoutParams.TYPE_APPLICATION_OVERLAY,
                        LayoutParams.FLAG_NOT_FOCUSABLE | LayoutParams.FLAG_NOT_TOUCHABLE, PixelFormat.TRANSLUCENT));
                dot.postDelayed(() -> {
                    try {
                        context.startForegroundService(new Intent(context, BubbleService.class));
                    } catch (RuntimeException e) {
                        App.log("button not started: " + e.getMessage());
                        on = false;
                    }
                    dot.postDelayed(() -> windows.removeView(dot), 3000);
                }, 300);
            } catch (RuntimeException e) {
                App.log("button not shown: " + e.getMessage());
                on = false;
            }
        });
    }

    @Override
    public void onCreate() {
        on = true;
        busy = SystemClock.elapsedRealtime();
        windows = getSystemService(WindowManager.class);
        place = getSharedPreferences("bubble", MODE_PRIVATE);
        getSystemService(NotificationManager.class).createNotificationChannel(
                new NotificationChannel("bubble", Lang.t("Editor button"), NotificationManager.IMPORTANCE_LOW));
        PendingIntent open = PendingIntent.getActivity(this, 0, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        PendingIntent stop = PendingIntent.getService(this, 0, new Intent(this, BubbleService.class).setAction(STOP), PendingIntent.FLAG_IMMUTABLE);
        Notification notification = new Notification.Builder(this, "bubble")
                .setSmallIcon(android.R.drawable.ic_menu_edit)
                .setContentTitle(Lang.t("The editor button is on"))
                .setContentText(Lang.t("It shows over a game that has Renpy Tools added."))
                .setContentIntent(open)
                .addAction(new Notification.Action.Builder(null, Lang.t("Turn off"), stop).build())
                .build();
        if (Build.VERSION.SDK_INT >= 34) {
            startForeground(1, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE);
        } else {
            startForeground(1, notification);
        }
        LinkProvider.allow(this);
        if (Settings.canDrawOverlays(this)) addBubble();
        handler.post(watch);
    }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        if (intent != null && STOP.equals(intent.getAction())) {
            off = true;
            stopSelf();
            return START_NOT_STICKY;
        }
        if (bubble == null && Settings.canDrawOverlays(this)) addBubble();
        return START_STICKY;
    }

    @Override
    public void onDestroy() {
        handler.removeCallbacks(watch);
        closePanel();
        if (bubble != null) windows.removeView(bubble);
        on = false;
    }

    @Override
    public IBinder onBind(Intent intent) {
        return null;
    }

    /** The button is only there while a game is. */
    private final Runnable watch = new Runnable() {
        @Override
        public void run() {
            handler.postDelayed(this, 500);
            boolean playing = Game.active() != null;
            if (playing) busy = SystemClock.elapsedRealtime();
            if (bubble != null) bubble.setVisibility(playing && panel == null ? View.VISIBLE : View.GONE);
            if (panel != null) panel.setVisibility(playing ? View.VISIBLE : View.GONE);
            if (SystemClock.elapsedRealtime() - busy > IDLE) stopSelf();
        }
    };

    private void addBubble() {
        bubble = Ui.bold(Ui.text(this, "EDIT", 14, Ui.TEXT));
        bubble.setContentDescription(Lang.t("Open the editor"));
        bubble.setTextAlignment(View.TEXT_ALIGNMENT_CENTER);
        bubble.setGravity(Gravity.CENTER);
        bubble.setVisibility(View.GONE);
        GradientDrawable circle = new GradientDrawable();
        circle.setShape(GradientDrawable.OVAL);
        circle.setColor(0xD91F7A4D);
        circle.setStroke(Ui.dp(this, 1), 0x80FFFFFF);
        bubble.setBackground(circle);

        int size = Ui.dp(this, 52);
        at = new LayoutParams(size, size, LayoutParams.TYPE_APPLICATION_OVERLAY,
                LayoutParams.FLAG_NOT_FOCUSABLE | LayoutParams.FLAG_LAYOUT_NO_LIMITS, PixelFormat.TRANSLUCENT);
        at.gravity = Gravity.TOP | Gravity.LEFT;
        // Counted from the real edge of the screen, also next to a camera hole.
        if (Build.VERSION.SDK_INT >= 28) at.layoutInDisplayCutoutMode = Build.VERSION.SDK_INT >= 30
                ? LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS : LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
        put();
        int slop = ViewConfiguration.get(this).getScaledTouchSlop();
        bubble.setOnClickListener(v -> openPanel());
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
                        if (!moved) {
                            v.performClick();
                            return true;
                        }
                        // As parts of the free space, so that it also fits when the phone is turned.
                        Point free = free();
                        place.edit().putFloat("x", (float) at.x / free.x).putFloat("y", (float) at.y / free.y).apply();
                        put();
                        return true;
                }
                return false;
            }
        });
        windows.addView(bubble, at);
    }

    private Point screen() {
        if (Build.VERSION.SDK_INT >= 30) {
            Rect bounds = windows.getMaximumWindowMetrics().getBounds();
            return new Point(bounds.width(), bounds.height());
        }
        Point size = new Point();
        windows.getDefaultDisplay().getRealSize(size);
        return size;
    }

    private Point free() {
        Point size = screen();
        return new Point(Math.max(1, size.x - at.width), Math.max(1, size.y - at.height));
    }

    /** Moves the button to its place, and never off the screen. */
    private void put() {
        Point free = free();
        at.x = Math.round(free.x * Math.max(0, Math.min(1, place.getFloat("x", 0.98f))));
        at.y = Math.round(free.y * Math.max(0, Math.min(1, place.getFloat("y", 0.35f))));
        if (bubble.isAttachedToWindow()) windows.updateViewLayout(bubble, at);
    }

    @Override
    public void onConfigurationChanged(Configuration config) {
        if (bubble != null) put();
        if (panel != null) windows.updateViewLayout(panel, panelPlace());
    }

    private LayoutParams panelPlace() {
        Point size = screen();
        int gap = Ui.dp(this, 12);
        LayoutParams where = new LayoutParams(Math.min(size.x - 2 * gap, Ui.dp(this, 760)), Math.min(size.y - 4 * gap, Ui.dp(this, 620)),
                LayoutParams.TYPE_APPLICATION_OVERLAY, LayoutParams.FLAG_NOT_TOUCH_MODAL, PixelFormat.TRANSLUCENT);
        where.gravity = Gravity.CENTER;
        where.softInputMode = LayoutParams.SOFT_INPUT_ADJUST_RESIZE;
        where.setTitle("Renpy Tools editor");
        return where;
    }

    private void openPanel() {
        if (panel != null) return;
        panelOpen = true;
        Lang.load();
        panel = new Panel(Lang.wrap(this), this::closePanel);
        windows.addView(panel, panelPlace());
        bubble.setVisibility(View.GONE);
    }

    private void closePanel() {
        panelOpen = false;
        if (panel == null) return;
        windows.removeView(panel);
        panel = null;
        if (bubble != null) bubble.setVisibility(View.VISIBLE);
    }
}
