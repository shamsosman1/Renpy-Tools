package io.github.shamsosman1.renpytools;

/** File access with more rights than this app has. Paths are relative to Android/data/<game>/files/. */
interface IFiles {
    /** Shizuku calls this one by its number when the service has to stop. */
    void destroy() = 16777114;

    /** One "size time name" line for each file, or null without the folder. The size is -1 when the file cannot be read. */
    String list(String game, String path) = 1;
    byte[] read(String game, String path, long offset, int max) = 2;
    /** Creates folders that are missing. Offset 0 starts the file again. */
    void write(String game, String path, long offset, in byte[] data) = 3;
    void setTime(String game, String path, long time) = 5;
    /** Takes the place of a file that is already there, in one step. */
    void move(String game, String from, String to) = 6;
    /** Does nothing when the file is not there. */
    void delete(String game, String path) = 4;
}
