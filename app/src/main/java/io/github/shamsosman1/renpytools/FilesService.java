package io.github.shamsosman1.renpytools;

import android.os.Parcel;
import android.os.RemoteException;
import android.system.ErrnoException;
import android.system.Os;

import java.io.BufferedInputStream;
import java.io.DataInputStream;
import java.io.File;
import java.io.FileDescriptor;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.RandomAccessFile;
import java.nio.ByteBuffer;

/** Runs outside the app, with the rights of adb: started by {@link Adb}, or by Shizuku. Only touches files below Android/data/<game>/files. */
public final class FilesService extends IFiles.Stub {

    private static final File DATA = new File("/storage/emulated/0/Android/data");

    /** {@link Adb} starts this. It answers the calls that come in, and ends with the connection. */
    public static void main(String[] args) throws IOException, RemoteException {
        FilesService files = new FilesService();
        DataInputStream in = new DataInputStream(new BufferedInputStream(System.in));
        FileOutputStream out = new FileOutputStream(FileDescriptor.out);
        out.write(ByteBuffer.allocate(4).putInt(Adb.HELLO).array());
        while (true) {
            int code;
            try {
                code = in.readInt();
            } catch (IOException e) {
                // The connection was closed.
                return;
            }
            byte[] sent = new byte[in.readInt()];
            in.readFully(sent);
            Parcel data = Parcel.obtain(), reply = Parcel.obtain();
            data.unmarshall(sent, 0, sent.length);
            data.setDataPosition(0);
            try {
                files.onTransact(code, data, reply, 0);
            } catch (RuntimeException e) {
                reply.setDataSize(0);
                reply.writeException(e);
            }
            byte[] answer = reply.marshall();
            out.write(ByteBuffer.allocate(4 + answer.length).putInt(answer.length).put(answer).array());
            data.recycle();
            reply.recycle();
        }
    }

    @Override
    public void destroy() {
        System.exit(0);
    }

    @Override
    public String list(String game, String path) {
        try {
            File folder = at(game, path);
            File[] files = folder.listFiles();
            if (files == null) {
                if (!folder.exists()) return null;
                // On some phones the whole folder is closed. That is like a file that only the game can read.
                if (path.equals("saves")) return "-1 0 closed";
                throw new IOException("Android does not let us open " + folder);
            }
            StringBuilder out = new StringBuilder();
            for (File file : files) {
                if (file.isFile()) {
                    out.append(file.canRead() ? file.length() : -1).append(' ').append(file.lastModified())
                            .append(' ').append(file.getName()).append('\n');
                }
            }
            return out.toString();
        } catch (IOException e) {
            throw failed(e);
        }
    }

    @Override
    public byte[] read(String game, String path, long offset, int max) {
        try (RandomAccessFile file = new RandomAccessFile(at(game, path), "r")) {
            byte[] data = new byte[(int) Math.max(0, Math.min(max, file.length() - offset))];
            file.seek(offset);
            file.readFully(data);
            return data;
        } catch (IOException e) {
            throw failed(e);
        }
    }

    @Override
    public void write(String game, String path, long offset, byte[] data) {
        try {
            File target = at(game, path);
            open(target.getParentFile());
            try (RandomAccessFile file = new RandomAccessFile(target, "rw")) {
                if (offset == 0) file.setLength(0);
                file.seek(offset);
                file.write(data);
            }
            if (offset == 0) Os.chmod(target.getPath(), 0666);
        } catch (IOException | ErrnoException e) {
            throw failed(e);
        }
    }

    @Override
    public void move(String game, String from, String to) {
        try {
            Os.rename(at(game, from).getPath(), at(game, to).getPath());
        } catch (IOException | ErrnoException e) {
            throw failed(e);
        }
    }

    @Override
    public void setTime(String game, String path, long time) {
        try {
            at(game, path).setLastModified(time);
        } catch (IOException e) {
            throw failed(e);
        }
    }

    @Override
    public void delete(String game, String path) {
        try {
            File target = at(game, path);
            if (target.exists() && !target.delete()) throw new IOException("Cannot delete " + path);
        } catch (IOException e) {
            throw failed(e);
        }
    }

    /**
     * Makes a folder that the game can use too. The game is a different user than we are, so it
     * needs the rights for "others". Other apps still cannot get past Android/data.
     */
    private static void open(File folder) throws IOException, ErrnoException {
        if (folder.isDirectory()) return;
        open(folder.getParentFile());
        if (!folder.mkdir()) throw new IOException("Cannot create " + folder);
        Os.chmod(folder.getPath(), 02777);
    }

    private static File at(String game, String path) throws IOException {
        if (!game.matches("[A-Za-z0-9_]+(\\.[A-Za-z0-9_]+)+")) throw new IOException("Not a game: " + game);
        File root = new File(DATA, game + "/files").getCanonicalFile();
        // Android makes this folder for the game itself. If we made it, the game could not use it.
        if (!root.isDirectory()) {
            File folder = root.getParentFile();
            throw new IOException(folder.exists() && !folder.canRead() ? "This phone keeps the folders of games closed, even now. It needs Android 12 or newer."
                    : "Open the game once first, so that it makes its folder.");
        }
        File file = new File(root, path).getCanonicalFile();
        if (!file.getPath().startsWith(root.getPath() + "/")) throw new IOException("Outside the game: " + path);
        return file;
    }

    /** Only a few exception types survive the trip back to the app. */
    private static RuntimeException failed(Exception e) {
        return new IllegalStateException(e.getMessage());
    }
}
