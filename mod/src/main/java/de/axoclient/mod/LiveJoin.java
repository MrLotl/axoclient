package de.axoclient.mod;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.concurrent.Executor;
import java.util.function.BiConsumer;

/**
 * "Beitreten" im Launcher, während das Spiel schon läuft: Der Launcher schickt die Adresse, das Spiel wechselt selbst.
 * Muss vor {@link AxoLink#start} angemeldet werden, weil die Begrüßung dem Launcher sagt, ob die Mod das kann.
 */
public final class LiveJoin {
	static final String MESSAGE = "connect";

	private LiveJoin() {}

	/**
	 * @param gameThread führt den Wechsel auf dem Render-Thread aus
	 * @param connect    bekommt Adresse und Anzeigename
	 */
	public static void register(Executor gameThread, BiConsumer<String, String> connect) {
		AxoLink.on(MESSAGE, data -> {
			if (data == null || !data.isJsonObject())
				return;
			String address = text(data.getAsJsonObject(), "address");
			if (address == null || address.isBlank())
				return;
			String name = text(data.getAsJsonObject(), "name");
			gameThread.execute(() -> connect.accept(address, name == null || name.isBlank() ? address : name));
		});
	}

	private static String text(JsonObject object, String key) {
		JsonElement value = object.get(key);
		return value != null && value.isJsonPrimitive() ? value.getAsString() : null;
	}
}
