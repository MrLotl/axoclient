package de.axoclient.mod.ui;

import com.mojang.blaze3d.platform.InputConstants;
import de.axoclient.mod.AxoHud;
import de.axoclient.mod.HudPlatform;
import de.axoclient.mod.hud.HudConfig;
import de.axoclient.mod.hud.HudProfiles;
import net.minecraft.client.input.KeyEvent;

import java.util.List;

/** Profilwechsel schreibt zuerst das bisherige Profil. Löschen erfordert zwei getrennte Klicks. */
final class ProfileDialog {
	private final MenuScreen menu;
	private String name = "";
	private String error = "";
	private boolean active, confirm;
	private List<String> profiles = List.of();

	ProfileDialog(MenuScreen menu) { this.menu = menu; }
	boolean open() { return active; }

	void show() {
		menu.overlay.closed();
		profiles = HudProfiles.list(AxoHud.config());
		name = error = "";
		confirm = false;
		active = true;
		HudPlatform.textInput(menu, true);
	}

	void close() {
		if (active) HudPlatform.textInput(menu, false);
		active = false;
	}

	void type(int code) {
		if (HudProfiles.allowed(code) && name.length() < HudProfiles.MAX_NAME) {
			name += (char) code;
			error = "";
			confirm = false;
		}
	}

	void key(KeyEvent event) {
		if (event.isEscape()) close();
		else if (event.key() == InputConstants.KEY_BACKSPACE && !name.isEmpty())
			name = name.substring(0, name.length() - 1);
		else if (event.key() == InputConstants.KEY_RETURN) duplicate();
	}

	private void duplicate() {
		String clean = HudProfiles.clean(name);
		if (clean.isBlank()) { error = "Bitte einen Profilnamen eingeben."; return; }
		if (profiles.stream().anyMatch(clean::equalsIgnoreCase)) { error = "Dieser Name ist bereits vergeben."; return; }
		HudConfig config = AxoHud.config();
		String old = config.activeProfile;
		var servers = List.copyOf(config.servers);
		if (!HudProfiles.save(config, clean)) {
			config.activeProfile = old;
			config.servers.clear();
			config.servers.addAll(servers);
			config.save();
			error = "Speichern fehlgeschlagen.";
			return;
		}
		close();
		menu.resetScroll();
		menu.notice("Profil „" + clean + "“ angelegt", null, null);
	}

	void draw(Gfx g) {
		HudConfig config = AxoHud.config();
		int x = menu.x + (MenuScreen.WIDTH - 520) / 2;
		int y = menu.y + (MenuScreen.HEIGHT - 328) / 2;
		g.fill(0, 0, g.width, g.height, Theme.SCRIM);
		menu.ui.hit(0, 0, g.width, g.height, this::close);
		g.box(x, y, 520, 328, 14, Theme.WINDOW, Theme.OUTLINE);
		menu.ui.block(x, y, 520, 328);
		x += 22;
		g.textMid("HUD-Profile", x, y + 29, 19, Gfx.BOLD, Theme.TEXT);
		menu.ghost(g, "Schließen", null, x + 372, y + 12, 32, 12, 7, 13, Theme.BUTTON, Theme.TEXT, Gfx.MEDIUM, this::close);
		g.textMid("Aktiv · " + config.activeProfile, x, y + 68, 14, Gfx.SEMIBOLD, Theme.TEXT_FROM);
		g.textMid("Aktuelles Profil unter neuem Namen kopieren", x, y + 100, 13, Gfx.MEDIUM, Theme.TEXT_DIM);
		g.box(x, y + 118, 318, 38, 7, Theme.INSET, Theme.TEXT_FROM);
		g.textMid(g.ellipsize(name + "│", 14, Gfx.MEDIUM, 294), x + 12, y + 137, 14, Gfx.MEDIUM, Theme.TEXT);
		menu.ghost(g, "Kopie erstellen", null, x + 332, y + 118, 38, 16, 7, 13, Theme.BUTTON, Theme.TEXT_FROM, Gfx.SEMIBOLD, this::duplicate);
		g.textMid(error, x, y + 174, 13, Gfx.MEDIUM, Theme.YELLOW_TEXT);
		g.hline(x, y + 193, 476, Theme.DIVIDER);
		if (HudProfiles.DEFAULT.equals(config.activeProfile)) {
			g.textMid("Das Standardprofil bleibt immer erhalten.", x, y + 225, 14, Gfx.MEDIUM, Theme.TEXT_DIM);
			g.textMid("Erstelle eine Kopie für automatische Serverwechsel.", x, y + 253, 13, Gfx.MEDIUM, Theme.MUTED);
			return;
		}
		String server = HudProfiles.currentServer();
		boolean linked = config.servers.contains(server);
		if (!server.isBlank()) {
			menu.ghost(g, linked ? "Serverzuordnung entfernen" : "Auf diesem Server automatisch aktivieren", null,
				x, y + 207, 38, 14, 7, 13, Theme.BUTTON, Theme.TEXT, Gfx.MEDIUM, () -> {
					if (linked) config.servers.remove(server);
					else if (config.servers.size() < 8) config.servers.add(server);
					else { error = "Höchstens acht Server pro Profil."; return; }
					config.save();
					confirm = false;
				});
		}
		menu.ghost(g, confirm ? "Endgültig löschen" : "Aktives Profil löschen", null, x, y + 265, 36, 14, 7, 13,
			Theme.BUTTON, Theme.YELLOW_TEXT, Gfx.MEDIUM, () -> {
				if (!confirm) { confirm = true; return; }
				if (HudProfiles.delete(config, config.activeProfile)) { close(); menu.resetScroll(); }
				else error = "Löschen fehlgeschlagen.";
			});
	}
}
