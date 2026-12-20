package de.axoclient.mod.ui;

import de.axoclient.mod.AxoHud;
import de.axoclient.mod.hud.HudConfig;

/** Änderungen an Profil und lokalen Menüoptionen werden getrennt gespeichert. */
final class SettingsTab {
	private final MenuScreen menu;

	SettingsTab(MenuScreen menu) {
		this.menu = menu;
	}

	int render(Gfx g, int x, int y, int w) {
		HudConfig config = AxoHud.config();
		MenuScreen.heading(g, "Aktives HUD-Profil · " + config.activeProfile, x, y + 9);
		row(g, x, y + 28, w, "Streamermodus", "Koordinaten, Chunk, Biom und Axo-Einblendungen ausblenden", config.streamerMode,
			() -> { config.streamerMode = !config.streamerMode; config.save(); });
		row(g, x, y + 94, w, "Raster", "Abstand im Editor · " + config.gridSize + " Pixel", config.grid,
			() -> { config.grid = !config.grid; config.save(); });
		row(g, x, y + 160, w, "Magnetisches Einrasten", "An anderen Anzeigen und am Bildschirmrand ausrichten", config.snap,
			() -> { config.snap = !config.snap; config.save(); });
		MenuScreen.heading(g, "Menü und Hinweise", x, y + 253);
		row(g, x, y + 272, w, "Menütöne", "Mausklicks akustisch bestätigen", MenuConfig.sounds,
			() -> { MenuConfig.sounds = !MenuConfig.sounds; MenuConfig.save(); });
		row(g, x, y + 338, w, "Benachrichtigungen", "Einladungen, Anfragen und Aktivitäten von Freunden", MenuConfig.toastsOn,
			() -> { MenuConfig.toastsOn = !MenuConfig.toastsOn; MenuConfig.save(); });
		int top = y + 410;
		g.rect(x, top, w, 44, 8, menu.ui.hover(x, top, w, 44) ? Theme.BUTTON_HOVER : Theme.BUTTON);
		g.textMid("Arten, Position und Dauer der Einblendungen", x + 16, top + 22, 14, Gfx.SEMIBOLD, Theme.TEXT_FROM);
		g.icon(Icons.CHEVRON_RIGHT, x + w - 34, top + 15, 14, Theme.TEXT);
		menu.ui.hit(x, top, w, 44, () -> {
			menu.select(MenuScreen.Tab.OVERLAY);
			menu.overlay.detail.showToasts();
			menu.resetScroll();
		});
		int zoomY = y + 464;
		g.textMid("Menügröße", x + 12, zoomY + 17, 14, Gfx.SEMIBOLD, Theme.TEXT);
		int dx = 0;
		for (int zoom : new int[]{80, 90, 100, 110, 115}) {
			int left = x + w - 390 + dx;
			g.rect(left, zoomY, 72, 34, 7, MenuConfig.zoom == zoom ? Theme.BUTTON_HOVER : Theme.PANEL);
			g.textCentered(zoom + " %", left + 36, zoomY + 17, 13, Gfx.MEDIUM,
				MenuConfig.zoom == zoom ? Theme.TEXT_FROM : Theme.TEXT);
			menu.ui.hit(left, zoomY, 72, 34, () -> { MenuConfig.zoom = zoom; MenuConfig.save(); });
			dx += 78;
		}
		return 502;
	}

	private void row(Gfx g, int x, int y, int w, String title, String hint, boolean value, Runnable action) {
		g.rect(x, y, w, 60, 9, menu.ui.hover(x, y, w, 60) ? Theme.BUTTON_HOVER : Theme.ROW);
		g.textMid(title, x + 16, y + 19, 14, Gfx.SEMIBOLD, Theme.TEXT);
		g.textMid(hint, x + 16, y + 41, 12, Gfx.REGULAR, Theme.TEXT_DIM);
		g.toggle(x + w - 54, y + 20, value);
		menu.ui.hit(x, y, w, 60, action);
	}
}
