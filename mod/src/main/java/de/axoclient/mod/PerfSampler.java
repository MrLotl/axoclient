package de.axoclient.mod;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;

import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;
import java.util.function.BooleanSupplier;
import java.util.function.IntSupplier;

/**
 * Misst einmal je Sekunde die Bildrate, solange man in der Welt ist und kein Menü offen hat, und schickt die Werte alle
 * 30 Sekunden als "perf" an den Launcher. Der Launcher vergleicht damit Spielsitzungen vor und nach Mod-Änderungen.
 */
public final class PerfSampler {
	private static final int BATCH = 30;

	private static final int[] samples = new int[BATCH];
	private static int count;

	private PerfSampler() {}

	/**
	 * @param fps     aktuelle Bildrate (Minecraft zählt sie selbst je Sekunde)
	 * @param playing ob gerade in der Welt ohne offenes Menü gespielt wird
	 */
	public static void start(IntSupplier fps, BooleanSupplier playing) {
		if (!AxoLink.configured())
			return;
		var executor = Executors.newSingleThreadScheduledExecutor(runnable -> {
			Thread thread = new Thread(runnable, "AxoClient Perf");
			thread.setDaemon(true);
			return thread;
		});
		executor.scheduleAtFixedRate(() -> sample(fps, playing), 5, 1, TimeUnit.SECONDS);
	}

	private static void sample(IntSupplier fps, BooleanSupplier playing) {
		try {
			if (!playing.getAsBoolean())
				return;
			samples[count++] = Math.max(0, fps.getAsInt());
			if (count < BATCH)
				return;
			JsonArray values = new JsonArray();
			for (int i = 0; i < count; i++)
				values.add(samples[i]);
			count = 0;
			JsonObject data = new JsonObject();
			data.add("fps", values);
			AxoLink.send("perf", data);
		} catch (RuntimeException ignored) {
			// Minecraft lädt gerade um oder beendet sich: nächste Sekunde erneut
		}
	}
}
