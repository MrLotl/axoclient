package de.axoclient.mod.mixin;

import de.axoclient.mod.PlayNames;
import net.minecraft.client.multiplayer.resolver.ServerNameResolver;
import net.minecraft.client.multiplayer.resolver.ServerAddress;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.ModifyVariable;

/** Serverliste, "Direkt verbinden" und Beitreten: Namen von AxoClient führen über den Launcher zum Server. */
@Mixin(ServerNameResolver.class)
public class ServerNameResolverMixin {
	@ModifyVariable(method = "resolveAddress", at = @At("HEAD"), argsOnly = true)
	private ServerAddress axoclient$playName(ServerAddress address) {
		String local = PlayNames.resolve(address.getHost());
		return local == null ? address : ServerAddress.parseString(local);
	}
}
