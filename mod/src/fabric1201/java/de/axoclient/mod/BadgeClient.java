package de.axoclient.mod;

import net.fabricmc.api.ClientModInitializer;

public final class BadgeClient implements ClientModInitializer {
	@Override
	public void onInitializeClient() {
		Client1201.init();
	}
}
