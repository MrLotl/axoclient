package de.axoclient.mod.mixin;

import de.axoclient.mod.Client1201;
import net.minecraft.client.gui.Gui;
import net.minecraft.client.gui.GuiGraphics;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(Gui.class)
abstract class GuiMixin {

	@Inject(method = "render", at = @At("TAIL"))
	private void axoclient$render(GuiGraphics graphics, float delta, CallbackInfo ci) {
		Client1201.render(graphics);
	}
}
