package de.axoclient.mod;

import net.fabricmc.api.ClientModInitializer;
import net.fabricmc.loader.api.FabricLoader;

import java.io.IOException;
import java.io.Reader;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Properties;

/**
 * Einstiegspunkt: liest die Adresse des AxoClient-Dienstes und verbindet sich mit dem Launcher. Der Launcher übergibt
 * beim Start -Daxoclient.api=... sowie Port und Token für {@link AxoLink}; ohne Launcher kann die Dienst-Adresse auch in
 * config/axoclient.properties (api=...) stehen.
 */
public class BadgeClient implements ClientModInitializer {
	@Override
	public void onInitializeClient() {
		String api = System.getProperty("axoclient.api");
		if (api == null || api.isBlank())
			api = readConfig();
		BadgeService.start(api);
		LiveJoin.register(task -> net.minecraft.client.Minecraft.getInstance().execute(task), Joining::connect);
		AxoLink.start(FabricLoader.getInstance().getModContainer("minecraft")
			.map(mod -> mod.getMetadata().getVersion().getFriendlyString()).orElse(""));
		ServerStatus.start();
		PerfSampler.start(() -> net.minecraft.client.Minecraft.getInstance().getFps(), () -> {
			var client = net.minecraft.client.Minecraft.getInstance();
			return client.level != null && client.player != null && HudPlatform.noScreenOpen(client);
		});
		CapeTextures.start();
		AxoPlatformImpl.install();
		EmoteHooks.init();
	}

	private static String readConfig() {
		Path file = FabricLoader.getInstance().getConfigDir().resolve("axoclient.properties");
		if (!Files.exists(file))
			return null;
		try (Reader reader = Files.newBufferedReader(file)) {
			Properties properties = new Properties();
			properties.load(reader);
			return properties.getProperty("api");
		} catch (IOException e) {
			return null;
		}
	}
}
