package de.axoclient.mod.mixin;

import de.axoclient.mod.PlayNames;
import net.minecraft.client.network.AllowedAddressResolver;
import net.minecraft.client.network.ServerAddress;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.ModifyVariable;

/** Serverliste, "Direkt verbinden" und Beitreten: Namen von AxoClient führen über den Launcher zum Server. */
@Mixin(AllowedAddressResolver.class)
public class AllowedAddressResolverMixin {
	@ModifyVariable(method = "resolve", at = @At("HEAD"), argsOnly = true)
	private ServerAddress axoclient$playName(ServerAddress address) {
		String local = PlayNames.resolve(address.getAddress());
		return local == null ? address : ServerAddress.parse(local);
	}
}
