package io.github.shamsosman1.renpytools.test;

import android.os.RemoteException;
import android.system.ErrnoException;
import android.system.Os;

import java.io.File;
import java.io.IOException;
import java.io.RandomAccessFile;

/** Runs inside Shizuku, with the rights of adb. Only touches the files of games in {@link Game}. */
public final class FilesService extends IFiles.Stub {

    private static final File DATA = new File("/storage/emulated/0/Android/data");

    @Override
    public void destroy() {
        System.exit(0);
    }

    @Override
    public String list(String game, String path) throws RemoteException {
        try {
            File[] files = at(game, path).listFiles();
            if (files == null) throw new IOException("Cannot open " + path);
            StringBuilder out = new StringBuilder();
            for (File file : files) {
                if (file.isFile()) {
                    out.append(file.canRead() ? file.length() : -1).append(' ').append(file.getName()).append('\n');
                }
            }
            return out.toString();
        } catch (IOException e) {
            throw failed(e);
        }
    }

    @Override
    public byte[] read(String game, String path, long offset, int max) throws RemoteException {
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
    public void write(String game, String path, long offset, byte[] data) throws RemoteException {
        try {
            File target = at(game, path);
            open(target.getParentFile());
            try (RandomAccessFile file = new RandomAccessFile(target, "rw")) {
                if (offset == 0) file.setLength(0);
                file.seek(offset);
                file.write(data);
            }
            Os.chmod(target.getPath(), 0666);
        } catch (IOException | ErrnoException e) {
            throw failed(e);
        }
    }

    @Override
    public void delete(String game, String path) throws RemoteException {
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
        if (Game.of(game) == null) throw new IOException("Not a known game: " + game);
        File root = new File(DATA, game + "/files").getCanonicalFile();
        File file = new File(root, path).getCanonicalFile();
        if (!file.getPath().startsWith(root.getPath() + "/")) throw new IOException("Outside the game: " + path);
        return file;
    }

    /** Only a few exception types survive the trip back to the app. */
    private static RuntimeException failed(Exception e) {
        return new IllegalStateException(e.toString());
    }
}
