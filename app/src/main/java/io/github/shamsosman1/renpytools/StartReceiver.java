package io.github.shamsosman1.renpytools;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/** A restart of the phone takes away the games' access to this app, so give it back. */
public final class StartReceiver extends BroadcastReceiver {
    @Override
    public void onReceive(Context context, Intent intent) {
        LinkProvider.allow(context);
    }
}
