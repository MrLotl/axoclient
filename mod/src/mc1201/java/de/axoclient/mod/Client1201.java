package de.axoclient.mod;

import com.mojang.blaze3d.platform.InputConstants;
import de.axoclient.mod.hud.*;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.Tooltip;
import net.minecraft.client.gui.screens.ConnectScreen;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.TitleScreen;
import net.minecraft.client.multiplayer.ServerData;
import net.minecraft.client.multiplayer.resolver.ServerAddress;
import net.minecraft.network.chat.Component;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.LightLayer;

import java.util.EnumMap;
import java.util.Map;

/** Gemeinsamer Minecraft-Adapter für die beiden 1.20.1-Loader. */
public final class Client1201 {
	private static final net.minecraft.resources.ResourceLocation ICON =
		net.minecraft.resources.ResourceLocation.tryParse("axoclient:textures/gui/axolotl.png");
	private static HudConfig config;
	private static final HudKeys.Shortcuts SHORTCUTS = new HudKeys.Shortcuts();
	private static String lastServer = "";

	private Client1201() {}

	public static void init() { config(); }

	private static HudConfig config() {
		if (config == null) {
			Minecraft client = Minecraft.getInstance();
			config = HudConfig.load(client.gameDirectory.toPath());
			LiveJoin.register(client, Client1201::connect);
			AxoLink.start("1.20.1");
			PerfSampler.start(client::getFps, () -> client.player != null && client.screen == null);
		}
		return config;
	}

	private static void connect(String address, String name) {
		Minecraft client = Minecraft.getInstance();
		if (!ServerAddress.isValidAddress(address))
			return;
		if (client.level != null) {
			client.level.disconnect();
			client.clearLevel();
		}
		ConnectScreen.startConnecting(new TitleScreen(), client, ServerAddress.parseString(address), new ServerData(name, address, false), false);
	}

	public static Button pauseButton(Screen parent) {
		Button button = new Button(parent.width - 26, 6, 20, 20, Component.literal("AxoClient"),
				b -> Minecraft.getInstance().setScreen(new Menu(parent)), label -> label.get()) {
			@Override public void renderString(GuiGraphics graphics, net.minecraft.client.gui.Font font, int color) {
				graphics.blit(ICON,
					getX() + 2, getY() + 4, 16, 12, 0, 0, 60, 46, 60, 46);
			}
		};
		button.setTooltip(Tooltip.create(Component.literal("AxoClient")));
		return button;
	}

	public static void tick() {
		Minecraft mc = Minecraft.getInstance();
		SHORTCUTS.poll(config(), key -> {
			try {
				int code = InputConstants.getKey(key).getValue();
				return code >= 0 && InputConstants.isKeyDown(mc.getWindow().getWindow(), code);
			} catch (IllegalArgumentException ignored) {
				return false;
			}
		}, mc.player != null && mc.screen == null, edit -> {
			Menu menu = new Menu(null);
			if (edit) menu.editor.startEditing();
			mc.setScreen(menu);
		});
		String server = mc.getCurrentServer() == null ? "" : mc.getCurrentServer().ip;
		if (!server.equals(lastServer)) {
			lastServer = server;
			HudProfiles.serverChanged(server);
		}
		var o = mc.options;
		HudInput.sample(o.keyUp.isDown(), o.keyLeft.isDown(), o.keyDown.isDown(), o.keyRight.isDown(),
			o.keyJump.isDown(), o.keyAttack.isDown(), o.keyUse.isDown());
	}

	public static void render(GuiGraphics graphics) {
		Minecraft mc = Minecraft.getInstance();
		if (mc.player == null || mc.level == null || mc.options.hideGui || mc.screen instanceof Menu) return;
		HudOverlay.draw(config(), new Painter(graphics), texts(), graphics.guiWidth(), graphics.guiHeight());
	}

	private static Map<HudModule, String> texts() {
		Minecraft mc = Minecraft.getInstance();
		var p = mc.player;
		var world = mc.level;
		var values = new EnumMap<HudModule, String>(HudModule.class);
		if (p == null || world == null) return values;
		values.put(HudModule.FPS, HudText.fps(mc.getFps()));
		values.put(HudModule.TIME, HudText.clock());
		values.put(HudModule.MEMORY, HudText.memory());
		values.put(HudModule.CPS, HudText.cps());
		values.put(HudModule.COORDS, HudText.coords(p.getX(), p.getY(), p.getZ()));
		values.put(HudModule.CHUNK, HudText.chunk(p.getX(), p.getZ()));
		values.put(HudModule.DIRECTION, HudText.direction(p.getYRot()));
		values.put(HudModule.SPEED, HudText.speed(p.getX(), p.getZ()));
		values.put(HudModule.WORLD_TIME, HudText.worldTime(world.getDayTime()));
		var pos = p.blockPosition();
		values.put(HudModule.LIGHT, HudText.light(world.getBrightness(LightLayer.BLOCK, pos), world.getBrightness(LightLayer.SKY, pos)));
		world.getBiome(pos).unwrapKey().ifPresent(key -> values.put(HudModule.BIOME,
			HudText.biome(key.location().getPath().replace('_', ' '))));
		var info = p.connection.getPlayerInfo(p.getUUID());
		if (info != null) values.put(HudModule.PING, HudText.ping(info.getLatency()));
		if (config().isEnabled(HudModule.CPU)) values.put(HudModule.CPU, HudText.cpu());
		if (config().isEnabled(HudModule.GPU)) values.put(HudModule.GPU, HudText.gpu());
		if (config().isEnabled(HudModule.EFFECTS))
			values.put(HudModule.EFFECTS, HudText.effects(p.getActiveEffects().stream().map(effect ->
				new HudText.EffectLine(effect.getEffect().getDisplayName().getString(), effect.getAmplifier() + 1,
					effect.getDuration())).toList()));
		return values;
	}

	private record Painter(GuiGraphics g) implements HudPainter {
		private static final EquipmentSlot[] SLOTS = { EquipmentSlot.HEAD, EquipmentSlot.CHEST, EquipmentSlot.LEGS,
			EquipmentSlot.FEET, EquipmentSlot.MAINHAND, EquipmentSlot.OFFHAND };

		public int textWidth(String text) { return Minecraft.getInstance().font.width(text); }
		public void text(String text, int x, int y, int color, boolean shadow) {
			if (g != null) g.drawString(Minecraft.getInstance().font, text, x, y, color, shadow);
		}
		public void fill(int x, int y, int w, int h, int color) {
			if (g != null) g.fill(x, y, x + w, y + h, color);
		}
		public void push(int x, int y, float scale) {
			if (g == null) return;
			g.pose().pushPose();
			g.pose().translate(x, y, 0);
			g.pose().scale(scale, scale, 1);
			g.pose().translate(-x, -y, 0);
		}
		public void pop() { if (g != null) g.pose().popPose(); }
		public float pixelScale() { return (float) Minecraft.getInstance().getWindow().getGuiScale(); }
		private ItemStack item(int slot) {
			var player = Minecraft.getInstance().player;
			return player == null ? ItemStack.EMPTY : player.getItemBySlot(SLOTS[slot]);
		}
		public boolean hasEquipment(int slot) { return !item(slot).isEmpty(); }
		public void equipment(int slot, int x, int y) {
			if (g == null) return;
			g.renderItem(item(slot), x, y);
			g.renderItemDecorations(Minecraft.getInstance().font, item(slot), x, y);
		}
		public String durability(int slot) {
			ItemStack item = item(slot);
			return item.isDamageableItem() ? Math.round(100f * (item.getMaxDamage() - item.getDamageValue()) / item.getMaxDamage()) + "%" : null;
		}
	}

	private static final class Menu extends Screen {
		private final Screen parent;
		private final HudEditor editor = new HudEditor(config(), false);

		Menu(Screen parent) {
			super(Component.literal("AxoClient"));
			this.parent = parent;
		}

		@Override public void render(GuiGraphics g, int x, int y, float delta) {
			editor.render(new Painter(g), texts(), width, height, x, y);
		}
		@Override public boolean mouseClicked(double x, double y, int button) {
			if (button == 1) editor.rightClick(new Painter(null), texts(), width, height, (int)x, (int)y);
			if (button == 0 && editor.mouseDown(new Painter(null), texts(), width, height, (int)x, (int)y)) onClose();
			return true;
		}
		@Override public boolean mouseDragged(double x, double y, int button, double dx, double dy) {
			if (button == 0) editor.mouseDrag(new Painter(null), texts(), width, height, (int)x, (int)y);
			return true;
		}
		@Override public boolean mouseReleased(double x, double y, int button) {
			if (button == 0) editor.mouseUp();
			return true;
		}
		@Override public boolean mouseScrolled(double x, double y, double amount) {
			editor.mouseScrolled(width, height, (int)x, (int)y, amount);
			return true;
		}
		@Override public boolean charTyped(char c, int modifiers) { return editor.charTyped(c); }
		@Override public boolean keyPressed(int code, int scan, int modifiers) {
			return editor.keyPressed(code, InputConstants.getKey(code, scan).getName()) || super.keyPressed(code, scan, modifiers);
		}
		@Override public void onClose() { Minecraft.getInstance().setScreen(parent); }
		@Override public void removed() { editor.close(); }
		@Override public boolean isPauseScreen() { return false; }
	}
}
