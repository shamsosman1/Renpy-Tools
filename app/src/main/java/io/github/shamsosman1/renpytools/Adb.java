package io.github.shamsosman1.renpytools;

import android.Manifest;
import android.content.Context;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.net.ConnectivityManager;
import android.net.NetworkCapabilities;
import android.os.Binder;
import android.os.Build;
import android.os.Parcel;
import android.os.RemoteException;
import android.os.SystemClock;
import android.provider.Settings;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;

import java.io.BufferedInputStream;
import java.io.DataInputStream;
import java.io.IOException;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.security.KeyPairGenerator;
import java.security.KeyStore;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.Callable;
import java.util.concurrent.Executors;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.ScheduledFuture;
import java.util.concurrent.TimeUnit;

import io.github.muntashirakon.adb.AdbConnection;
import io.github.muntashirakon.adb.AdbPairingRequiredException;
import io.github.muntashirakon.adb.AdbStream;
import io.github.muntashirakon.adb.PairingConnectionCtx;
import io.github.muntashirakon.adb.android.AdbMdns;

/**
 * The adb of this phone itself, reached through Android's Wireless debugging. It has the rights to
 * open the folders of games. It can do much more, so it only ever runs {@link FilesService}, and only
 * while a job needs it. From Android 11. Not for the UI thread.
 */
final class Adb implements AutoCloseable {

    static final boolean POSSIBLE = Build.VERSION.SDK_INT >= 30;
    /** What {@link FilesService} says first. */
    static final int HELLO = 0x52545631;

    private static final String HOST = "127.0.0.1";
    private static final String WIRELESS = "adb_wifi_enabled";
    private static final ScheduledExecutorService WATCH = Executors.newSingleThreadScheduledExecutor();

    private final AdbConnection connection;

    // What is set up ----------------------------------------------------------------

    private static SharedPreferences store() {
        return App.context.getSharedPreferences("adb", Context.MODE_PRIVATE);
    }

    static boolean paired() {
        return store().getBoolean("paired", false);
    }

    static boolean on() {
        return Settings.Global.getInt(App.context.getContentResolver(), WIRELESS, 0) == 1;
    }

    /** This app gets the permission to switch Wireless debugging on and off at its first connection. */
    static boolean canSwitch() {
        return App.context.checkSelfPermission(Manifest.permission.WRITE_SECURE_SETTINGS) == PackageManager.PERMISSION_GRANTED;
    }

    static boolean ready() {
        return paired() && (on() || canSwitch());
    }

    private static void turn(boolean on) {
        Settings.Global.putInt(App.context.getContentResolver(), WIRELESS, on ? 1 : 0);
        // Remembered, so that it is switched off later even if this app is closed halfway.
        store().edit().putBoolean("switched", on).commit();
    }

    /** Before the user switches Wireless debugging on only for this app, so that this app switches it off again. */
    static void borrow() {
        if (!on()) store().edit().putBoolean("switched", true).commit();
    }

    /** Only when it was switched on for this app. */
    private static void switchOff() {
        if (canSwitch() && store().getBoolean("switched", false)) turn(false);
    }

    /** Made inside Android's key store, which never hands it out, not even to this app. */
    private static KeyStore.PrivateKeyEntry key() throws Exception {
        KeyStore keys = KeyStore.getInstance("AndroidKeyStore");
        keys.load(null);
        if (!keys.containsAlias("adb")) {
            KeyPairGenerator maker = KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_RSA, "AndroidKeyStore");
            maker.initialize(new KeyGenParameterSpec.Builder("adb", KeyProperties.PURPOSE_SIGN | KeyProperties.PURPOSE_DECRYPT)
                    .setKeySize(2048)
                    .setDigests(KeyProperties.DIGEST_NONE, KeyProperties.DIGEST_SHA256)
                    .setSignaturePaddings(KeyProperties.SIGNATURE_PADDING_RSA_PKCS1)
                    // The encryption library does the padding itself.
                    .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                    .build());
            maker.generateKeyPair();
        }
        return (KeyStore.PrivateKeyEntry) keys.getEntry("adb", null);
    }

    /** Android chooses another port each time, and only tells it by calling it out on the network. Null when it does not. */
    private static Integer port(String service, int seconds) throws InterruptedException {
        BlockingQueue<Integer> found = new LinkedBlockingQueue<>();
        AdbMdns search = new AdbMdns(App.context, service, (host, port) -> {
            if (port > 0) found.add(port);
        });
        search.start();
        try {
            return found.poll(seconds, TimeUnit.SECONDS);
        } finally {
            search.stop();
        }
    }

    // Pairing -------------------------------------------------------------------------

    /** `code` is what Android shows in its pairing window, which has to stay open. */
    static void pair(String code) throws Exception {
        Integer port = port(AdbMdns.SERVICE_TYPE_TLS_PAIRING, 8);
        if (port == null) throw new Exception("Android's window with the code is not open. Tap Pair device with pairing code, and type the new code here.");
        KeyStore.PrivateKeyEntry key = key();
        try (PairingConnectionCtx pairing = new PairingConnectionCtx(HOST, port, code.getBytes(StandardCharsets.UTF_8),
                key.getPrivateKey(), key.getCertificate(), "RenpyTools")) {
            pairing.start();
        } catch (IOException e) {
            App.log("pairing: " + e + " " + e.getCause());
            throw new Exception("Android did not take this code. Look at the code again and type it here.");
        }
        store().edit().putBoolean("paired", true).commit();
    }

    // The connection ------------------------------------------------------------------

    /** Switches Wireless debugging on when it is off, until {@link #close}. */
    static Adb open() throws Exception {
        boolean on = on();
        if (!on) {
            ConnectivityManager networks = App.context.getSystemService(ConnectivityManager.class);
            NetworkCapabilities now = networks.getNetworkCapabilities(networks.getActiveNetwork());
            if (now == null || !now.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)) throw new Exception("Connect to Wi-Fi first. Android only opens the folders of games then.");
            turn(true);
        }
        try {
            // The first time in a network, Android asks the user.
            return new Adb(find(on ? 20 : 45, on && canSwitch()));
        } catch (Exception e) {
            switchOff();
            throw e;
        }
    }

    /** Just after switching on, the port from last time can still be called out. So this goes on until one answers. */
    private static AdbConnection find(int seconds, boolean mayRestart) throws Exception {
        KeyStore.PrivateKeyEntry key = key();
        for (long end = SystemClock.elapsedRealtime() + seconds * 1000L; SystemClock.elapsedRealtime() < end; Thread.sleep(500)) {
            Integer port = port(AdbMdns.SERVICE_TYPE_TLS_CONNECT, 5);
            if (port == null) {
                if (mayRestart) {
                    // Android 12 stops calling it out after a while. This starts it again.
                    mayRestart = false;
                    Settings.Global.putInt(App.context.getContentResolver(), WIRELESS, 0);
                    Thread.sleep(500);
                    Settings.Global.putInt(App.context.getContentResolver(), WIRELESS, 1);
                }
                continue;
            }
            try {
                return AdbConnection.create(HOST, port, key.getPrivateKey(), key.getCertificate(), Build.VERSION.SDK_INT);
            } catch (IOException ignored) {
                // Nobody is there any more.
            }
        }
        throw new Exception("Android's Wireless debugging did not answer. Turn it off and on again. If Android asks about this network, tick Always allow and tap Allow. Then try again.");
    }

    private Adb(AdbConnection found) throws Exception {
        connection = found;
        try {
            if (!connection.connect(15, TimeUnit.SECONDS, true)) throw new Exception("Android's Wireless debugging did not answer. Try again.");
            if (!canSwitch()) {
                AdbStream grant = run("pm grant " + BuildConfig.APPLICATION_ID + " " + Manifest.permission.WRITE_SECURE_SETTINGS);
                try {
                    limited(() -> App.all(grant.openInputStream(), 1 << 16));
                } catch (IOException ignored) {
                    // The library reports the normal end of a command like this.
                }
                // Some phones refuse this. Then the user switches Wireless debugging on and off.
                if (!canSwitch()) App.log("This phone does not let us switch Wireless debugging.");
            }
        } catch (AdbPairingRequiredException e) {
            connection.close();
            store().edit().putBoolean("paired", false).commit();
            throw new Exception("Android has forgotten Renpy Tools. Pair it once more: follow the steps on the first screen.");
        } catch (Exception e) {
            connection.close();
            throw e;
        }
    }

    private AdbStream run(String command) throws Exception {
        return limited(() -> connection.open("exec:" + command));
    }

    /** The library can wait forever for an answer. Closing the connection ends that. */
    private <T> T limited(Callable<T> work) throws Exception {
        ScheduledFuture<?> end = WATCH.schedule(() -> {
            connection.close();
            return null;
        }, 20, TimeUnit.SECONDS);
        try {
            return work.call();
        } finally {
            end.cancel(false);
        }
    }

    /** Starts {@link FilesService} with the rights of adb. It ends when the connection does. */
    IFiles files() throws Exception {
        AdbStream stream = run("CLASSPATH='" + App.context.getApplicationInfo().sourceDir + "' app_process /system/bin " + FilesService.class.getName() + " 2>/dev/null");
        // Buffered, because reading single bytes goes wrong in the library.
        DataInputStream in = new DataInputStream(new BufferedInputStream(stream.openInputStream()));
        if (limited(in::readInt) != HELLO) throw new Exception("Android did not start the file access. Try again.");
        return IFiles.Stub.asInterface(new Binder() {
            @Override
            protected boolean onTransact(int code, Parcel data, Parcel reply, int flags) throws RemoteException {
                byte[] sent = data.marshall();
                // One write, which the library cannot split, because it does not wait between the parts.
                byte[] packet = ByteBuffer.allocate(8 + sent.length).putInt(code).putInt(sent.length).put(sent).array();
                try {
                    byte[] answer = limited(() -> {
                        stream.write(packet, 0, packet.length);
                        byte[] all = new byte[in.readInt()];
                        in.readFully(all);
                        return all;
                    });
                    reply.unmarshall(answer, 0, answer.length);
                    return true;
                } catch (Exception e) {
                    App.log("adb: " + e);
                    throw new RemoteException("The connection to Android broke off. Try again.");
                }
            }
        });
    }

    @Override
    public void close() {
        try {
            connection.close();
        } catch (IOException e) {
            App.log("adb: " + e);
        }
        switchOff();
    }
}
