package io.github.shamsosman1.renpytools;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.RemoteInput;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.os.Build;
import android.os.Bundle;

import java.util.stream.Collectors;

/**
 * A notification to type the pairing code into. Android's window with the code closes when the user
 * leaves it for another app, but not for the notifications.
 */
public final class PairReceiver extends BroadcastReceiver {

    private static final int ID = 2;
    /** True after pairing, until the main screen has tried it out. */
    static boolean paired;

    static void ask(Context context, String line) {
        show(context, "Type the 6-digit code here", line, true);
    }

    private static void show(Context context, String title, String line, boolean ask) {
        NotificationManager notifications = context.getSystemService(NotificationManager.class);
        notifications.createNotificationChannel(new NotificationChannel("pair", Lang.t("Pairing"), NotificationManager.IMPORTANCE_HIGH));
        PendingIntent open = PendingIntent.getActivity(context, 0, new Intent(context, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        Notification.Builder made = new Notification.Builder(context, "pair")
                .setSmallIcon(android.R.drawable.ic_menu_edit)
                .setContentTitle(Lang.t(title))
                .setContentText(Lang.t(line))
                .setStyle(new Notification.BigTextStyle().bigText(Lang.t(line)))
                .setContentIntent(open)
                .setAutoCancel(true);
        if (ask) {
            // Android puts what the user types into it, so it has to be changeable.
            PendingIntent answer = PendingIntent.getBroadcast(context, 0, new Intent(context, PairReceiver.class),
                    PendingIntent.FLAG_UPDATE_CURRENT | (Build.VERSION.SDK_INT >= 31 ? PendingIntent.FLAG_MUTABLE : 0));
            made.addAction(new Notification.Action.Builder(null, Lang.t("Type the code"), answer)
                    .addRemoteInput(new RemoteInput.Builder("code").setLabel(Lang.t("6 digits")).build()).build());
        }
        notifications.notify(ID, made.build());
    }

    static void hide(Context context) {
        context.getSystemService(NotificationManager.class).cancel(ID);
    }

    @Override
    public void onReceive(Context context, Intent intent) {
        Bundle typed = RemoteInput.getResultsFromIntent(intent);
        if (typed == null) return;
        // An Arabic keyboard has digits of its own.
        String code = String.valueOf(typed.getCharSequence("code")).chars().filter(Character::isDigit).mapToObj(c -> "" + Character.digit(c, 10)).collect(Collectors.joining());
        PendingResult result = goAsync();
        App.WORK.execute(() -> {
            try {
                Adb.pair(code);
                paired = true;
                try {
                    // At once, because Android 12 soon stops calling out where to connect.
                    GameFiles.check();
                } catch (Exception e) {
                    // The main screen tries again, and tells what is wrong.
                    App.log("first connection: " + e);
                } finally {
                    GameFiles.close();
                }
                show(context, "Paired", "Tap here to go back to Renpy Tools.", false);
            } catch (Exception e) {
                App.log("pairing: " + e);
                ask(context, e.getMessage() == null ? "That did not work. Try again." : e.getMessage());
            } finally {
                result.finish();
            }
        });
    }
}
