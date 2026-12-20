package de.axoclient.mod;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.Locale;
import java.util.Map;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * Namen wie {@code lukas.play.axoclient.app} führen oft zu einem Server ohne offenen Port. Dorthin kommt nur der Launcher:
 * Er baut die Verbindung auf und nennt einen Port auf diesem PC, mit dem sich das Spiel dann verbindet.
 */
public final class PlayNames {
	static final String FEATURE = "names";
	private static final String REQUEST = "resolve";
	static final String ANSWER = "resolved";
	private static final String[] SUFFIXES = {".play.axoclient.app", ".link.axoclient.app"};
	/** So lange darf der Aufbau dauern, danach versucht es das Spiel selbst mit dem Namen. */
	private static final long TIMEOUT_SECONDS = 30;

	private static final Map<Integer, CompletableFuture<String>> WAITING = new ConcurrentHashMap<>();
	private static final AtomicInteger NEXT = new AtomicInteger();

	private PlayNames() {}

	public static boolean handles(String host) {
		if (host == null)
			return false;
		String name = host.toLowerCase(Locale.ROOT);
		for (String suffix : SUFFIXES)
			if (name.length() > suffix.length() && name.endsWith(suffix))
				return true;
		return false;
	}

	/**
	 * Fragt den Launcher nach dem Weg. Wartet auf die Antwort, also nie auf dem Render-Thread aufrufen.
	 *
	 * @return "127.0.0.1:Port" oder null, wenn die Adresse ganz normal aufgelöst werden soll
	 */
	public static String resolve(String host) {
		if (!handles(host) || !AxoLink.supports(FEATURE))
			return null;
		int id = NEXT.incrementAndGet();
		CompletableFuture<String> answer = new CompletableFuture<>();
		WAITING.put(id, answer);
		try {
			JsonObject request = new JsonObject();
			request.addProperty("id", id);
			request.addProperty("address", host);
			if (!AxoLink.send(REQUEST, request))
				return null;
			String address = answer.get(TIMEOUT_SECONDS, TimeUnit.SECONDS);
			// Nur Adressen auf diesem PC. Alles andere löst das Spiel selbst auf.
			return address != null && AxoLink.loopbackPort(address) > 0 ? address : null;
		} catch (InterruptedException e) {
			Thread.currentThread().interrupt();
			return null;
		} catch (ExecutionException | TimeoutException e) {
			return null;
		} finally {
			WAITING.remove(id);
		}
	}

	static void answered(JsonElement data) {
		if (data == null || !data.isJsonObject() || !data.getAsJsonObject().has("id"))
			return;
		CompletableFuture<String> waiting = WAITING.get(data.getAsJsonObject().get("id").getAsInt());
		if (waiting == null)
			return;
		JsonElement address = data.getAsJsonObject().get("address");
		waiting.complete(address != null && address.isJsonPrimitive() ? address.getAsString() : null);
	}
}
