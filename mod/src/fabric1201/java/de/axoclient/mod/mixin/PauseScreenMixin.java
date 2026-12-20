package de.axoclient.mod.mixin;

import de.axoclient.mod.Client1201;
import net.minecraft.client.gui.screens.PauseScreen;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(PauseScreen.class)
abstract class PauseScreenMixin extends Screen {
	private PauseScreenMixin(Component title) { super(title); }

	@Inject(method = "init", at = @At("TAIL"))
	private void axoclient$init(CallbackInfo ci) {
		if (!children().isEmpty()) addRenderableWidget(Client1201.pauseButton(this));
	}
}
