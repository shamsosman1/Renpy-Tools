package io.github.shamsosman1.renpytools;

import java.io.File;
import java.net.InetAddress;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import java.util.Random;

/** The phone's side of moving saves, on this computer. run.sh lets the Windows app talk to it. */
final class ShareTest {
    public static void main(String[] args) throws Exception {
        File folder = new File(args[0]), saves = new File(folder, "phone.zip"), came = new File(folder, "came.zip");
        byte[] data = new byte[3_500_000];
        new Random(1).nextBytes(data);
        Files.write(saves.toPath(), data);
        Share.Shelf shelf = new Share.Shelf() {
            public File give() {
                return saves;
            }

            public int take(File file) throws Exception {
                if (file.length() < 100) throw new Exception("There are no saves in this file.");
                Files.copy(file.toPath(), came.toPath(), StandardCopyOption.REPLACE_EXISTING);
                return 7;
            }

            public void news(String line) {
                System.err.println("phone: " + line);
            }
        };
        Share share = new Share("Test game", shelf, folder, InetAddress.getLoopbackAddress());
        System.out.println(share.code);
        System.in.read();
        share.close();
    }
}
