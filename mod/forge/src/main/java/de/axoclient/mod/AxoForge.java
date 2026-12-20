package de.axoclient.mod;

import net.minecraft.client.gui.screens.PauseScreen;
import net.minecraftforge.api.distmarker.Dist;
import net.minecraftforge.client.event.RenderGuiEvent;
import net.minecraftforge.client.event.ScreenEvent;
import net.minecraftforge.event.TickEvent;
import net.minecraftforge.eventbus.api.SubscribeEvent;
import net.minecraftforge.fml.common.Mod;

@Mod("axoclient")
public final class AxoForge {
	@Mod.EventBusSubscriber(modid = "axoclient", value = Dist.CLIENT)
	public static final class Events {
		@SubscribeEvent
		public static void tick(TickEvent.ClientTickEvent event) {
			if (event.phase == TickEvent.Phase.END) Client1201.tick();
		}

		@SubscribeEvent
		public static void hud(RenderGuiEvent.Post event) {
			Client1201.render(event.getGuiGraphics());
		}

		@SubscribeEvent
		public static void pause(ScreenEvent.Init.Post event) {
			if (event.getScreen() instanceof PauseScreen pause && !pause.children().isEmpty())
				event.addListener(Client1201.pauseButton(pause));
		}
	}
}
