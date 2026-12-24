package io.github.shamsosman1.renpytools;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;

import com.k2fsa.sherpa.onnx.GeneratedAudio;
import com.k2fsa.sherpa.onnx.GenerationConfig;
import com.k2fsa.sherpa.onnx.OfflineTts;
import com.k2fsa.sherpa.onnx.OfflineTtsConfig;
import com.k2fsa.sherpa.onnx.OfflineTtsModelConfig;
import com.k2fsa.sherpa.onnx.OfflineTtsSupertonicModelConfig;

import java.io.File;
import java.io.FileNotFoundException;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.util.Collections;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * Makes speech for the games. It has a process of its own, because the model needs a lot of
 * memory and an error in it would close everything around it. Android closes the process when no
 * game uses it any more.
 */
public final class VoiceProvider extends ContentProvider {

    /** One line after the other. */
    private static final ExecutorService MAKE = Executors.newSingleThreadExecutor();
    private static volatile OfflineTts engine;
    private static volatile String problem;
    private static volatile boolean started;

    static Uri uri() {
        return Uri.parse("content://" + BuildConfig.APPLICATION_ID + ".voices");
    }

    @Override
    public boolean onCreate() {
        return true;
    }

    /** "state" starts the engine the first time, and says how far it is. */
    @Override
    public Bundle call(String method, String arg, Bundle extras) {
        getContext().enforceCallingUriPermission(uri(), Intent.FLAG_GRANT_READ_URI_PERMISSION, "Not a game this app knows");
        if (!"state".equals(method)) throw new IllegalArgumentException(method);
        String wrong = problem;
        // After a problem, the next question tries again.
        if (wrong == null) start();
        else problem = null;
        Bundle answer = new Bundle();
        answer.putBoolean("ready", engine != null);
        answer.putString("problem", wrong);
        return answer;
    }

    private static synchronized void start() {
        if (started) return;
        started = true;
        MAKE.execute(() -> {
            try {
                if (!Voices.here()) throw new IOException("Open Renpy Tools and download the voices.");
                long begun = System.nanoTime();
                OfflineTts made = load();
                made.generateWithConfig("Hello.", request(0, 1, 5));
                engine = made;
                App.log(String.format("Voices ready in %.1f s", (System.nanoTime() - begun) / 1e9));
            } catch (Throwable e) {
                // Also an Error: a phone that has no engine for its processor.
                App.log("Voices: " + e);
                problem = e instanceof IOException ? e.getMessage() : "The voices do not work on this phone.";
                started = false;
            }
        });
    }

    private static OfflineTts load() {
        String at = Voices.folder().getPath() + File.separator;
        OfflineTtsSupertonicModelConfig files = new OfflineTtsSupertonicModelConfig(at + "duration_predictor.onnx", at + "text_encoder.onnx",
                at + "vector_estimator.onnx", at + "vocoder.onnx", at + "tts.json", at + "unicode_indexer.bin", at + "voices.bin");
        OfflineTtsModelConfig model = new OfflineTtsModelConfig();
        model.setSupertonic(files);
        // Half of the cores, because the game needs some too.
        model.setNumThreads(Math.max(1, Math.min(4, Runtime.getRuntime().availableProcessors() / 2)));
        OfflineTtsConfig config = new OfflineTtsConfig();
        config.setModel(model);
        config.setMaxNumSentences(1);
        config.setSilenceScale(1);
        return new OfflineTts(null, config);
    }

    private static GenerationConfig request(int voice, float speed, int quality) {
        GenerationConfig request = new GenerationConfig();
        request.setSilenceScale(1);
        request.setSid(voice);
        request.setSpeed(speed);
        request.setNumSteps(quality);
        request.setExtra(Collections.singletonMap("lang", "en"));
        return request;
    }

    /** /say?voice=&speed=&pitch=&quality=&text= is a WAV file. It is empty when there is nothing to hear. */
    @Override
    public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        try {
            int voice = Integer.parseInt(uri.getQueryParameter("voice")), quality = Integer.parseInt(uri.getQueryParameter("quality"));
            float speed = Float.parseFloat(uri.getQueryParameter("speed")), pitch = Float.parseFloat(uri.getQueryParameter("pitch"));
            String text = uri.getQueryParameter("text");
            ParcelFileDescriptor[] pipe = ParcelFileDescriptor.createPipe();
            MAKE.execute(() -> {
                try (OutputStream out = new ParcelFileDescriptor.AutoCloseOutputStream(pipe[1])) {
                    OfflineTts engine = VoiceProvider.engine;
                    if (engine != null) out.write(wave(engine.generateWithConfig(text, request(voice, speed / pitch, quality)), pitch));
                } catch (IOException | RuntimeException e) {
                    App.log("Voices: " + e);
                }
            });
            return pipe[0];
        } catch (IOException | RuntimeException e) {
            throw new FileNotFoundException(e.toString());
        }
    }

    /** Leaves out the half second of silence on each side. */
    private static byte[] wave(GeneratedAudio audio, float pitch) {
        float[] samples = audio.getSamples();
        int rate = audio.getSampleRate(), hop = rate / 200, first = 0, last = samples.length - 1;
        while (first < samples.length && Math.abs(samples[first]) < 0.008) first += hop;
        while (last > first && Math.abs(samples[last]) < 0.008) last -= hop;
        first = Math.max(0, first - rate / 25);
        int length = Math.min(samples.length, last + rate / 6) - first;
        if (length <= 0) return new byte[0];

        // Playing at a different rate shifts the pitch.
        int playedAt = (int) (rate * pitch);
        ByteBuffer out = ByteBuffer.allocate(44 + 2 * length).order(ByteOrder.LITTLE_ENDIAN);
        out.put("RIFF".getBytes()).putInt(36 + 2 * length).put("WAVEfmt ".getBytes()).putInt(16).putShort((short) 1).putShort((short) 1)
                .putInt(playedAt).putInt(2 * playedAt).putShort((short) 2).putShort((short) 16).put("data".getBytes()).putInt(2 * length);
        for (int i = 0; i < length; i++) out.putShort((short) Math.max(-32768, Math.min(32767, Math.round(samples[first + i] * 32767))));
        return out.array();
    }

    @Override
    public String getType(Uri uri) {
        return "audio/wav";
    }

    @Override
    public Cursor query(Uri uri, String[] projection, String selection, String[] args, String order) {
        return null;
    }

    @Override
    public Uri insert(Uri uri, ContentValues values) {
        return null;
    }

    @Override
    public int delete(Uri uri, String selection, String[] args) {
        return 0;
    }

    @Override
    public int update(Uri uri, ContentValues values, String selection, String[] args) {
        return 0;
    }
}
