package de.axoclient.mod;

import net.minecraft.client.MinecraftClient;
import net.minecraft.client.gui.screen.TitleScreen;
import net.minecraft.client.gui.screen.multiplayer.ConnectScreen;
import net.minecraft.client.network.ServerAddress;
import net.minecraft.client.network.ServerInfo;

/** Wechselt aus dem laufenden Spiel direkt auf einen anderen Server (gleiche Instanz). */
final class Joining {
	private Joining() {}

	static void connect(String address, String name) {
		MinecraftClient client = MinecraftClient.getInstance();
		if (!ServerAddress.isValid(address))
			return;
		if (client.world != null) {
			client.world.disconnect();
			client.disconnect();
		}
		ServerInfo info = new ServerInfo(name, address, ServerInfo.ServerType.OTHER);
		ConnectScreen.connect(new TitleScreen(), client, ServerAddress.parse(address), info, false, null);
	}
}
