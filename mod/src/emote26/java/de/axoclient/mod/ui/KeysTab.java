package de.axoclient.mod.ui;

import com.mojang.blaze3d.platform.InputConstants;
import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.input.KeyEvent;
import net.minecraft.network.chat.Component;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * Tab "Tasten": Tastenkonflikte lösen wie einen Merge-Konflikt. Je doppelt belegter Taste wählt man, welche Aktion sie
 * behält; die anderen belegt man per Tastendruck neu oder lässt sie ohne Taste. Gespeichert wird sofort (options.txt).
 */
final class KeysTab {
	private final MenuScreen m;
	/** Belegung, die gerade auf einen Tastendruck wartet, sonst null. */
	private KeyMapping capturing;

	KeysTab(MenuScreen m) {
		this.m = m;
	}

	/** Gruppen von zwei oder mehr Aktionen auf derselben Taste (ohne Zusatztasten, wie Minecraft sie vergleicht). */
	static List<List<KeyMapping>> conflicts() {
		Map<String, List<KeyMapping>> byKey = new LinkedHashMap<>();
		for (KeyMapping mapping : Minecraft.getInstance().options.keyMappings) {
			if (mapping.isUnbound())
				continue;
			byKey.computeIfAbsent(mapping.saveString(), k -> new ArrayList<>()).add(mapping);
		}
		List<List<KeyMapping>> result = new ArrayList<>();
		for (List<KeyMapping> group : byKey.values())
			if (group.size() > 1)
				result.add(group);
		return result;
	}

	static int count() {
		return conflicts().size();
	}

	void cancel() { capturing = null; }

	boolean capturing() {
		return capturing != null;
	}

	/** Tastendruck, während eine Belegung neu vergeben wird: Esc bricht ab. */
	boolean keyPressed(KeyEvent event) {
		if (capturing == null)
			return false;
		if (!event.isEscape())
			assign(capturing, InputConstants.getKey(event));
		capturing = null;
		return true;
	}

	/** Mausklick, während eine Belegung neu vergeben wird: linke Taste nur außerhalb der Knöpfe (die Ui behandelt ihn). */
	boolean mouseClicked(int button) {
		if (capturing == null || button == InputConstants.MOUSE_BUTTON_LEFT)
			return false;
		assign(capturing, InputConstants.Type.MOUSE.getOrCreate(button));
		capturing = null;
		return true;
	}

	private void assign(KeyMapping mapping, InputConstants.Key key) {
		Minecraft client = Minecraft.getInstance();
		capturing = null;
		mapping.setKey(key);
		KeyMapping.resetMapping();
		client.options.save();
		Sounds.click();
	}

	private static String actionName(KeyMapping mapping) {
		return Component.translatable(mapping.getName()).getString();
	}

	private static String owner(KeyMapping mapping) {
		String[] parts = mapping.getName().split("\\.");
		return parts.length >= 3 && !"hotbar".equals(parts[1]) ? parts[1] : "Minecraft";
	}

	int render(Gfx g, int x, int y, int w, int h) {
		Ui ui = m.ui;
		List<List<KeyMapping>> all = conflicts();
		int at = y;
		MenuScreen.heading(g, "AxoClient", x, at + 7);
		at += 24;
		for (KeyMapping mapping : new KeyMapping[]{Keys.menu, Keys.wheel, Keys.edit}) {
			if (mapping == null) continue;
			int top = at;
			g.rect(x, top, w, 46, 8, Theme.PANEL);
			String name = mapping == Keys.menu ? "AxoClient öffnen" : mapping == Keys.wheel ? "Emote-Rad" : "HUD bearbeiten";
			g.textMid(name, x + 14, top + 23, 14, Gfx.SEMIBOLD, Theme.TEXT);
			boolean waiting = capturing == mapping;
			String label = waiting ? "Taste drücken …" : mapping.isUnbound() ? "Nicht belegt" : Keys.label(mapping);
			int keyX = x + w - 404;
			g.box(keyX, top + 7, 157, 32, 7, Theme.BUTTON, waiting ? Theme.TEXT_FROM : Theme.OUTLINE);
			g.textCentered(g.ellipsize(label, 13, Gfx.MEDIUM, 145), keyX + 78, top + 23, 13, Gfx.MEDIUM, Theme.TEXT);
			ui.hit(keyX, top + 7, 157, 32, () -> capturing = waiting ? null : mapping);
			m.ghost(g, "Lösen", null, keyX + 168, top + 7, 32, 14, 7, 13, Theme.BUTTON, Theme.TEXT_DIM, Gfx.MEDIUM,
				() -> assign(mapping, InputConstants.UNKNOWN));
			m.ghost(g, "Standard", null, keyX + 260, top + 7, 32, 14, 7, 13, Theme.BUTTON, Theme.TEXT_DIM, Gfx.MEDIUM,
				() -> assign(mapping, mapping.getDefaultKey()));
			at += 51;
		}
		at += 14;
		MenuScreen.heading(g, all.isEmpty() ? "Tastenbelegung" : "Tastenkonflikte: " + all.size(), x, at + 7);
		at += 22;
		if (all.isEmpty()) {
			at += MenuScreen.paragraph(g, "Keine Konflikte: jede Taste hat genau eine Aufgabe.", x, at, w, 13, Gfx.REGULAR, Theme.TEXT_SOFT, 20,
				false);
			return at - y;
		}
		at += MenuScreen.paragraph(g, "Wähle je Taste, welche Aktion sie behält. Die anderen belegst du neu (klicken, dann Taste oder "
			+ "Maustaste drücken) oder lässt sie ohne Taste.", x, at, w, 12.5F, Gfx.REGULAR, Theme.MUTED, 19, false) + 12;

		for (List<KeyMapping> group : all) {
			int cardH = 44 + group.size() * 44 + 10;
			g.rect(x, at, w, cardH, 12, Theme.PANEL);
			String keyLabel = group.get(0).getTranslatedKeyMessage().getString();
			int kw = g.kbd(keyLabel, x + 14, at + 22, 22, 11.5F, Theme.KBD, Theme.TEXT_STRONG);
			g.textMid(group.size() + " Aktionen auf dieser Taste", x + 14 + kw + 10, at + 22, 12.5F, Gfx.REGULAR, Theme.MUTED);
			int row = at + 44;
			for (KeyMapping mapping : group) {
				int ry = row;
				boolean hover = ui.hover(x + 8, ry, w - 16, 40);
				if (hover)
					g.rect(x + 8, ry, w - 16, 40, 8, Theme.ROW);
				g.textMid(g.ellipsize(actionName(mapping), 13.5F, Gfx.SEMIBOLD, w - 330), x + 20, ry + 13, 13.5F, Gfx.SEMIBOLD,
					Theme.TEXT_STRONG);
				g.textMid(owner(mapping), x + 20, ry + 29, 11.5F, Gfx.REGULAR, Theme.MUTED_2);

				int right = x + w - 18;
				boolean waiting = capturing == mapping;
				String label = waiting ? "Taste drücken …" : "Neu belegen";
				int nw = Math.round(g.width(label, 12.5F, Gfx.SEMIBOLD)) + 24;
				int bx = right - nw;
				if (waiting) {
					g.box(bx, ry + 6, nw, 28, 7, Theme.BUTTON, Theme.ACCENT_LINE);
					g.textMid(label, bx + 12, ry + 20, 12.5F, Gfx.SEMIBOLD, Theme.ACCENT_TEXT);
					ui.hit(bx, ry + 6, nw, 28, () -> capturing = null);
				} else
					m.ghost(g, label, null, bx, ry + 6, 28, 12, 7, 12.5F, Theme.BUTTON, Theme.TEXT, Gfx.SEMIBOLD, () -> capturing = mapping);
				String clear = "Ohne Taste";
				int cw = Math.round(g.width(clear, 12.5F, Gfx.MEDIUM)) + 24;
				m.ghost(g, clear, null, bx - 8 - cw, ry + 6, 28, 12, 7, 12.5F, Theme.BUTTON, Theme.TEXT_SOFT, Gfx.MEDIUM,
					() -> assign(mapping, InputConstants.UNKNOWN));
				// "Behält die Taste": alle anderen dieser Gruppe ohne Taste
				String keep = "Behalten";
				int kpw = Math.round(g.width(keep, 12.5F, Gfx.MEDIUM)) + 24;
				m.ghost(g, keep, Icons.CHECK, bx - 16 - cw - kpw - 22, ry + 6, 28, 12, 7, 12.5F, Theme.GREEN_BG, Theme.GREEN, Gfx.MEDIUM, () -> {
					for (KeyMapping other : group)
						if (other != mapping)
							assign(other, InputConstants.UNKNOWN);
					m.notice("„" + actionName(mapping) + "“ behält " + keyLabel, null, null);
				});
				row += 44;
			}
			at += cardH + 12;
		}
		return at - y;
	}
}
