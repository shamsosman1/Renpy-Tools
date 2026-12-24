package io.github.shamsosman1.renpytools;

import android.app.Application;
import android.content.Context;
import android.util.Log;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.security.MessageDigest;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public final class App extends Application {

    /** Everything that touches files, one after the other. */
    static final ExecutorService WORK = Executors.newSingleThreadExecutor();
    static Context context;

    @Override
    public void onCreate() {
        super.onCreate();
        context = this;
    }

    static void log(String line) {
        Log.i("RenpyTools", line);
    }

    static byte[] asset(String path) throws IOException {
        try (InputStream in = context.getAssets().open(path)) {
            return all(in, 64 << 20);
        }
    }

    /** Everything in a stream, but never more than `max` bytes. */
    static byte[] all(InputStream in, int max) throws IOException {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        byte[] part = new byte[64 * 1024];
        for (int n; (n = in.read(part)) > 0; ) {
            out.write(part, 0, n);
            if (out.size() > max) throw new IOException("The file is too big.");
        }
        return out.toByteArray();
    }

    static String sha256(byte[] data) throws Exception {
        return hex(MessageDigest.getInstance("SHA-256").digest(data));
    }

    static String hex(byte[] data) {
        StringBuilder out = new StringBuilder();
        for (byte b : data) out.append(String.format("%02x", b));
        return out.toString();
    }
}
