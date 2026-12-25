package io.github.shamsosman1.renpytools;

import java.io.BufferedInputStream;
import java.io.BufferedOutputStream;
import java.io.Closeable;
import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.NetworkInterface;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.SocketTimeoutException;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.Collections;

import javax.crypto.Cipher;
import javax.crypto.Mac;
import javax.crypto.SecretKeyFactory;
import javax.crypto.spec.IvParameterSpec;
import javax.crypto.spec.PBEKeySpec;
import javax.crypto.spec.SecretKeySpec;

/**
 * Moves backups of saves between this phone and a PC, straight over the Wi-Fi. The code on the
 * screen holds this phone's address and a secret that is new each time. Everything is encrypted
 * with that secret, and pc/Share.cs is the other side.
 */
final class Share implements Closeable {

    /** What the PC can take from here, and what happens to what it sends. */
    interface Shelf {
        /** Null when there is nothing to take. */
        File give();

        /** Returns how many saves came. The file is deleted afterwards. */
        int take(File file) throws Exception;

        /** Called when it is over or something came, with a line for the user. */
        void news(String line);
    }

    /** Without the letters that look like others. */
    private static final String LETTERS = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private static final int PORT = 47615;
    private static final int PART = 1 << 20;
    private static final long MOST = 500L << 20;
    private static final int MINUTES = 10;

    /** For the user to type on the PC. */
    final String code;
    private final String name;
    private final Shelf shelf;
    private final File work;
    private final String secret;
    private final ServerSocket server;

    /** Starts to listen, for ten minutes. `work` is a folder for files on their way. */
    Share(String name, Shelf shelf, File work) throws Exception {
        this(name, shelf, work, address());
    }

    Share(String name, Shelf shelf, File work, InetAddress here) throws Exception {
        this.name = name;
        this.shelf = shelf;
        this.work = work;
        byte[] random = new byte[6];
        new SecureRandom().nextBytes(random);
        code = letters(ByteBuffer.allocate(10).put(here.getAddress()).put(random).array());
        secret = hex(random);
        server = new ServerSocket(PORT, 1, here);
        new Thread(this::listen, "share").start();
    }

    /** This phone in the Wi-Fi, and not in the mobile network or a VPN. */
    private static InetAddress address() throws Exception {
        InetAddress best = null;
        for (NetworkInterface net : Collections.list(NetworkInterface.getNetworkInterfaces())) {
            if (!net.isUp() || net.isLoopback() || net.getName().matches("(rmnet|ccmni|tun|ppp|dummy).*")) continue;
            for (InetAddress one : Collections.list(net.getInetAddresses())) {
                if (one instanceof Inet4Address && one.isSiteLocalAddress() && (best == null || net.getName().startsWith("wlan"))) best = one;
            }
        }
        if (best == null) throw new Exception("Connect this phone to the Wi-Fi first, the same one that your PC uses.");
        return best;
    }

    private static String letters(byte[] data) {
        StringBuilder out = new StringBuilder();
        java.math.BigInteger left = new java.math.BigInteger(1, data);
        for (int shift = data.length * 8 - 5; shift >= 0; shift -= 5) {
            out.append(LETTERS.charAt(left.shiftRight(shift).intValue() & 31));
            if (shift > 0 && shift % 20 == 0) out.append(' ');
        }
        return out.toString();
    }

    private static String hex(byte[] data) {
        StringBuilder out = new StringBuilder();
        for (byte b : data) out.append(String.format("%02x", b));
        return out.toString();
    }

    private void listen() {
        long end = System.nanoTime() + MINUTES * 60_000_000_000L;
        String last = "";
        try {
            for (int wrong = 0; wrong < 5; ) {
                try (Socket pc = next(end)) {
                    pc.setSoTimeout(30_000);
                    Pipe pipe = new Pipe(pc, secret);
                    String wish;
                    try {
                        wish = pipe.text();
                    } catch (SecurityException e) {
                        wrong++;
                        last = "Someone tried a wrong code five times, so this is closed. Try again.";
                        continue;
                    }
                    answer(pipe, wish);
                } catch (SocketTimeoutException e) {
                    if (System.nanoTime() >= end) {
                        last = "Ten minutes are over, so the code does not work any more.";
                        break;
                    }
                } catch (Exception e) {
                    if (server.isClosed()) return;
                    shelf.news("The PC did not finish: " + e.getMessage());
                }
            }
        } finally {
            boolean mine = !server.isClosed();
            close();
            if (mine) shelf.news(last);
        }
    }

    private Socket next(long end) throws IOException {
        server.setSoTimeout((int) Math.max(1, (end - System.nanoTime()) / 1_000_000));
        return server.accept();
    }

    private void answer(Pipe pipe, String wish) throws Exception {
        File here = shelf.give();
        if (wish.equals("look")) {
            pipe.text(name + "\n" + (here == null ? 0 : here.length()));
        } else if (wish.equals("get") && here != null) {
            pipe.file(here);
            if (pipe.text().equals("ok")) shelf.news("Your PC has the saves now.");
        } else if (wish.equals("put")) {
            File part = new File(work, "from-the-pc.part");
            try {
                pipe.fileTo(part);
                int saves;
                try {
                    saves = shelf.take(part);
                } catch (Exception e) {
                    pipe.text("no " + e.getMessage());
                    throw e;
                }
                pipe.text("ok " + saves);
                shelf.news("The saves from your PC are in the list now. Tap them to restore them.");
            } finally {
                part.delete();
            }
        }
    }

    boolean open() {
        return !server.isClosed();
    }

    @Override
    public void close() {
        try {
            server.close();
        } catch (IOException e) {
            // It is of no use any more either way.
        }
    }

    /** One connection. Each message has its number and a seal, so that nobody can change, repeat or leave out one. */
    private static final class Pipe {
        private final DataInputStream in;
        private final DataOutputStream out;
        private final SecretKeySpec key, seal;
        private long sent, got;

        Pipe(Socket socket, String secret) throws Exception {
            in = new DataInputStream(new BufferedInputStream(socket.getInputStream()));
            out = new DataOutputStream(new BufferedOutputStream(socket.getOutputStream()));
            byte[] salt = new byte[32];
            in.readFully(salt, 0, 16);
            byte[] mine = new byte[16];
            new SecureRandom().nextBytes(mine);
            System.arraycopy(mine, 0, salt, 16, 16);
            out.write(mine);
            out.flush();
            byte[] both = SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(new PBEKeySpec(secret.toCharArray(), salt, 100_000, 512)).getEncoded();
            key = new SecretKeySpec(both, 0, 32, "AES");
            seal = new SecretKeySpec(both, 32, 32, "HmacSHA256");
        }

        private byte[] seal(char who, long number, byte[] data) throws Exception {
            Mac mac = Mac.getInstance("HmacSHA256");
            mac.init(seal);
            mac.update(ByteBuffer.allocate(9).put((byte) who).putLong(number).array());
            return mac.doFinal(data);
        }

        void send(byte[] data, int length) throws Exception {
            Cipher cipher = Cipher.getInstance("AES/CBC/PKCS5Padding");
            byte[] iv = new byte[16];
            new SecureRandom().nextBytes(iv);
            cipher.init(Cipher.ENCRYPT_MODE, key, new IvParameterSpec(iv));
            byte[] closed = cipher.doFinal(data, 0, length);
            byte[] all = ByteBuffer.allocate(16 + closed.length).put(iv).put(closed).array();
            out.writeInt(all.length);
            out.write(all);
            out.write(seal('P', sent++, all));
            out.flush();
        }

        byte[] receive() throws Exception {
            int length = in.readInt();
            if (length < 32 || length > PART + 64) throw new SecurityException("not ours");
            byte[] all = new byte[length], there = new byte[32];
            in.readFully(all);
            in.readFully(there);
            if (!MessageDigest.isEqual(there, seal('C', got++, all))) throw new SecurityException("a wrong code");
            Cipher cipher = Cipher.getInstance("AES/CBC/PKCS5Padding");
            cipher.init(Cipher.DECRYPT_MODE, key, new IvParameterSpec(all, 0, 16));
            return cipher.doFinal(all, 16, length - 16);
        }

        void text(String text) throws Exception {
            byte[] data = text.getBytes(StandardCharsets.UTF_8);
            send(data, data.length);
        }

        String text() throws Exception {
            return new String(receive(), StandardCharsets.UTF_8);
        }

        void file(File file) throws Exception {
            text(String.valueOf(file.length()));
            byte[] part = new byte[PART];
            try (FileInputStream from = new FileInputStream(file)) {
                for (int n; (n = from.read(part)) > 0; ) send(part, n);
            }
        }

        void fileTo(File file) throws Exception {
            long left = Long.parseLong(text());
            if (left <= 0 || left > MOST) throw new IOException("The file is too big.");
            try (FileOutputStream to = new FileOutputStream(file)) {
                while (left > 0) {
                    byte[] part = receive();
                    if (part.length == 0 || part.length > left) throw new IOException("not what was announced");
                    to.write(part);
                    left -= part.length;
                }
            }
        }
    }
}
