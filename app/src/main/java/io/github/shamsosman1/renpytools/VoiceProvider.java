package io.github.shamsosman1.renpytools;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Binder;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.os.Process;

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
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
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

    /**
     * "state", for games, starts the engine the first time and says how far it is. "prepare", for
     * the app itself, comes right after the download.
     */
    @Override
    public Bundle call(String method, String arg, Bundle extras) {
        if ("prepare".equals(method) && Binder.getCallingUid() == Process.myUid()) {
            try {
                prepare();
                return Bundle.EMPTY;
            } catch (IOException e) {
                throw new IllegalStateException(e.getMessage());
            }
        }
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

    private static final String[] MODELS = {"duration_predictor.onnx", "text_encoder.onnx", "vector_estimator.onnx", "vocoder.onnx"};
    private static final String SESSION = "SessionConfig.session.";

    private static OfflineTts load() throws IOException {
        prepare();
        // Half of the cores, because the game needs some too. Without "spinning", a thread that
        // waits leaves its core to the game.
        return engine(Voices.prepared(), MODELS, allVoices(new File(Voices.prepared(), "voices.bin")), Math.max(1, Math.min(4, Runtime.getRuntime().availableProcessors() / 2)),
                "EnableCpuMemArena=0\n" + SESSION + "intra_op.allow_spinning=0\n");
    }

    /**
     * Done once. The engine rearranges the model for the processor when it loads it, which takes
     * 300 MB of memory. Here it writes the result to storage instead. From there, Android reads
     * the parts it needs, and can forget them again when the game needs the memory.
     */
    private static synchronized void prepare() throws IOException {
        File from = Voices.folder(), to = Voices.prepared(), part = new File(to.getParentFile(), "voices.part");
        if (to.isDirectory()) return;
        if (!from.isDirectory()) throw new IOException("Open Renpy Tools and download the voices.");
        if (to.getParentFile().getUsableSpace() < 500L << 20) throw new IOException("The voices need 500 MB of free storage.");
        long begun = System.nanoTime();
        Voices.delete(part);
        if (!part.mkdir()) throw new IOException("Cannot create " + part);
        for (String name : new String[]{"tts.json", "unicode_indexer.bin", "voices.bin"}) Files.copy(new File(from, name).toPath(), new File(part, name).toPath());
        String small = MODELS[0];
        for (String name : MODELS) {
            // The engine only loads four models at a time, and each writes over the one before. So
            // the one to prepare goes last.
            engine(from, new String[]{small, small, small, name}, new File(from, "voices.bin"), 2, "EnableCpuMemArena=0\n"
                    + SESSION + "optimized_model_filepath=" + new File(part, name) + "\n"
                    + SESSION + "optimized_model_external_initializers_file_name=" + name + ".data\n"
                    + SESSION + "optimized_model_external_initializers_min_size_in_bytes=1024\n"
                    + SESSION + "save_external_prepacked_constant_initializers=1\n").release();
        }
        if (!part.renameTo(to)) throw new IOException("Cannot name " + to);
        Voices.delete(from);
        App.log(String.format("Voices prepared in %.1f s", (System.nanoTime() - begun) / 1e9));
    }

    /**
     * The voices of the pack, and after them the younger ones: mixes of the plain voices, from the
     * table YOUNGER in the games' own script. "F2 1 F5 -.2" is all of woman 2, less a fifth of woman 5.
     */
    private static File allVoices(File plain) throws IOException {
        String script = new String(App.asset("zz_voices.rpy"), StandardCharsets.UTF_8), mark = "YOUNGER = \"\"\"";
        int start = script.indexOf(mark) + mark.length();
        List<String[]> mixes = new ArrayList<>();
        for (String row : script.substring(start, script.indexOf("\"\"\"", start)).split("\n"))
            if (row.contains("/")) mixes.add(row.substring(0, row.indexOf('/')).trim().split(" +"));

        ByteBuffer in = ByteBuffer.wrap(Files.readAllBytes(plain.toPath())).order(ByteOrder.LITTLE_ENDIAN);
        // The header: voices, rows, columns of how each voice sounds, and the same of its timing.
        long[] head = new long[6];
        for (int i = 0; i < 6; i++) head[i] = in.getLong();
        int count = (int) head[0], at = in.position();
        int[] sizes = {(int) (head[1] * head[2]), (int) (head[4] * head[5])};
        ByteBuffer out = ByteBuffer.allocate(at + 4 * (count + mixes.size()) * (sizes[0] + sizes[1])).order(ByteOrder.LITTLE_ENDIAN);
        head[0] = head[3] = count + mixes.size();
        for (long i : head) out.putLong(i);
        for (int size : sizes) {
            out.put(in.array(), at, 4 * size * count);
            for (String[] mix : mixes) {
                for (int i = 0; i < size; i++) {
                    float sum = 0;
                    for (int n = 0; n < mix.length; n += 2) {
                        int voice = (mix[n].charAt(0) == 'M' ? 14 : 0) + mix[n].charAt(1) - '1';
                        sum += Float.parseFloat(mix[n + 1]) * in.getFloat(at + 4 * (voice * size + i));
                    }
                    out.putFloat(sum);
                }
            }
            at += 4 * size * count;
        }
        File all = new File(App.context.getCacheDir(), "voices-all.bin");
        Files.write(all.toPath(), out.array());
        return all;
    }

    private static OfflineTts engine(File folder, String[] models, File voices, int threads, String settings) throws IOException {
        String at = folder.getPath() + File.separator;
        File options = new File(App.context.getCacheDir(), "voice-engine.txt");
        Files.write(options.toPath(), settings.getBytes(StandardCharsets.UTF_8));
        OfflineTtsModelConfig model = new OfflineTtsModelConfig();
        model.setSupertonic(new OfflineTtsSupertonicModelConfig(at + models[0], at + models[1], at + models[2], at + models[3],
                at + "tts.json", at + "unicode_indexer.bin", voices.getPath()));
        model.setNumThreads(threads);
        model.setProvider("cpu:" + options);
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
