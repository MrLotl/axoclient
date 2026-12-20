package de.axoclient.mod;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

/** Unveränderliche Launcher-Daten für Menüs ohne versionsspezifische Texturen. */
public record SocialSnapshot(boolean available, boolean canInvite, List<Friend> friends, Set<String> invited) {
	public record Friend(String uuid, String name, String relation, String state) {}
	public static final SocialSnapshot EMPTY = new SocialSnapshot(false, false, List.of(), Set.of());
	public static volatile SocialSnapshot current = EMPTY;

	private static String text(JsonObject data, String key) {
		return data.has(key) && data.get(key).isJsonPrimitive() ? data.get(key).getAsString() : "";
	}

	static void update(JsonElement message) {
		if (message == null || !message.isJsonObject()) return;
		JsonObject data = message.getAsJsonObject();
		List<Friend> friends = new ArrayList<>();
		Set<String> invited = new HashSet<>();
		if (data.has("friends") && data.get("friends").isJsonArray()) {
			for (JsonElement element : data.getAsJsonArray("friends")) {
				if (!element.isJsonObject()) continue;
				JsonObject f = element.getAsJsonObject();
				String uuid = text(f, "uuid"), name = text(f, "name");
				if (!uuid.isBlank() && !name.isBlank())
					friends.add(new Friend(uuid, name, text(f, "relation"), text(f, "state")));
			}
		}
		if (data.has("invited") && data.get("invited").isJsonArray())
			for (JsonElement element : data.getAsJsonArray("invited"))
				if (element.isJsonPrimitive()) invited.add(element.getAsString());
		boolean here = data.has("here") && data.get("here").isJsonObject()
			&& !text(data.getAsJsonObject("here"), "address").isBlank();
		current = new SocialSnapshot(Boolean.parseBoolean(text(data, "available")), here, List.copyOf(friends), Set.copyOf(invited));
	}

	static void invitation(JsonElement message) {
		if (message == null || !message.isJsonObject()) return;
		var data = message.getAsJsonObject();
		var old = current;
		var invited = new HashSet<>(old.invited());
		String uuid = text(data, "uuid");
		if (Boolean.parseBoolean(text(data, "invited"))) invited.add(uuid);
		else invited.remove(uuid);
		current = new SocialSnapshot(old.available(), old.canInvite(), old.friends(), Set.copyOf(invited));
	}

	public static void send(String action, Friend friend) {
		if (!AxoLink.supports("social") || !current.friends().contains(friend)) return;
		JsonObject data = new JsonObject();
		data.addProperty("uuid", friend.uuid());
		AxoLink.send(action, data);
	}
}
