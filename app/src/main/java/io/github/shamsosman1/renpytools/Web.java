package io.github.shamsosman1.renpytools;

import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;

/** Downloads from this app's page on GitHub. Nothing about the phone or the games is sent. */
final class Web {

    static final String REPO = "shamsosman1/Renpy-Tools";
    static final String FILES = "https://raw.githubusercontent.com/" + REPO + "/main/";
    static final String LATEST = "https://api.github.com/repos/" + REPO + "/releases/latest";
    static final String GUIDE = "https://github.com/" + REPO + "/blob/main/MAKE-YOUR-OWN-TOOL.md";

    static byte[] get(String url, int max) throws IOException {
        try (InputStream in = open(url)) {
            return App.all(in, max);
        }
    }

    static InputStream open(String url) throws IOException {
        HttpURLConnection connection = (HttpURLConnection) new URL(url).openConnection();
        connection.setConnectTimeout(15000);
        connection.setReadTimeout(30000);
        connection.setRequestProperty("User-Agent", "RenpyTools");
        try {
            int code = connection.getResponseCode();
            if (code != 200) throw new IOException(code == 404 ? "Nothing is published there yet." : "GitHub answered with error " + code + ". Try again later.");
            return connection.getInputStream();
        } catch (java.net.UnknownHostException e) {
            throw new IOException("There is no internet connection.");
        }
    }
}
