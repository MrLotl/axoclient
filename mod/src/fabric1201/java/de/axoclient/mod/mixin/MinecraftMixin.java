package de.axoclient.mod.mixin;

import de.axoclient.mod.Client1201;
import net.minecraft.client.Minecraft;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(Minecraft.class)
abstract class MinecraftMixin {

	@Inject(method = "tick", at = @At("TAIL"))
	private void axoclient$tick(CallbackInfo ci) {
		Client1201.tick();
	}
}
