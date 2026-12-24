package io.github.shamsosman1.renpytools.test;

/** File access that Shizuku runs for us. Paths are relative to Android/data/<game>/files/. */
interface IFiles {
    /** Shizuku calls this one by its number when the service has to stop. */
    void destroy() = 16777114;

    /** One "size name" line for each file. The size is -1 when the file cannot be read. */
    String list(String game, String path) = 1;
    byte[] read(String game, String path, long offset, int max) = 2;
    /** Creates folders that are missing. Offset 0 starts the file again. */
    void write(String game, String path, long offset, in byte[] data) = 3;
    void delete(String game, String path) = 4;
}
