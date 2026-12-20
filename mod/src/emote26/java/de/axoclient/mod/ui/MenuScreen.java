package de.axoclient.mod.ui;

import com.mojang.blaze3d.platform.InputConstants;
import de.axoclient.mod.AxoLink;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.input.CharacterEvent;
import net.minecraft.client.input.KeyEvent;
import net.minecraft.client.input.MouseButtonEvent;
import net.minecraft.network.chat.Component;

import java.util.ArrayList;
import java.util.List;

/** Zentrierte Navigation mit gemeinsamen Kopf- und Fußzeilen. */
public final class MenuScreen extends Screen {
	public enum Tab {
		OVERLAY("HUD"), FRIENDS("Freunde"), EMOTES("Emotes"), CAPE("Capes"), KEYS("Tasten"), SETTINGS("Einstellungen");

		final String label;

		Tab(String label) {
			this.label = label;
		}
	}

	public static final int WIDTH = 884;
	public static final int HEIGHT = 662;
	static final int HEAD = 100;
	private static final int FOOT = 44;

	/** Zuletzt gewählter Tab (beim nächsten Öffnen wieder). */
	private static Tab lastTab = Tab.OVERLAY;

	private Screen previous;
	final SettingsTab settings = new SettingsTab(this);
	final Ui ui = new Ui();
	Tab tab = lastTab;
	private final int[] scroll = new int[Tab.values().length];
	private int contentHeight;
	private int viewHeight;

	final FriendsTab friends = new FriendsTab(this);
	final EmotesTab emotes = new EmotesTab(this);
	final OverlayTab overlay = new OverlayTab(this);
	final CapeTab cape = new CapeTab(this);
	final KeysTab keys = new KeysTab(this);
	final ProfileDialog profiles = new ProfileDialog(this);
	final JoinDialog join = new JoinDialog(this);

	/** Kurzer Hinweis unten im Fenster (z. B. "Einladung an … gesendet") und was "Zurückziehen" tut. */
	private String notice;
	private Runnable noticeUndo;
	private String noticeUndoLabel;
	private long noticeUntil;

	/** Zeitpunkt, bis zu dem "Erneut verbinden" dreht. */
	long retryingUntil;

	int x;
	int y;

	public MenuScreen() {
		super(Component.literal("AxoClient"));
	}

	public static MenuScreen open(Tab tab) {
		MenuScreen screen = new MenuScreen();
		Screen current = Minecraft.getInstance().gui.screen();
		if (current instanceof net.minecraft.client.gui.screens.PauseScreen)
			screen.previous = current;
		if (tab != null)
			screen.tab = tab;
		Minecraft.getInstance().setScreenAndShow(screen);
		return screen;
	}

	/** Öffnet den Overlay-Tab direkt mit den Einstellungen eines Widgets (null = Einblendungen). */
	public static void openWidget(de.axoclient.mod.hud.HudModule module) {
		MenuScreen screen = open(Tab.OVERLAY);
		screen.select(Tab.OVERLAY);
		if (module == null)
			screen.overlay.detail.showToasts();
		else
			screen.overlay.detail.show(module);
	}

	/** Inhalt des aktuellen Tabs wieder von oben zeigen. */
	void resetScroll() {
		scroll[tab.ordinal()] = 0;
	}

	@Override
	public void extractBackground(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float delta) {
		// Kein Weichzeichner von Minecraft: der kostet in jedem Bild viel Grafikleistung und lässt das halbdurchsichtige
		// Fenster milchig wirken. Den Schleier zeichnet draw() selbst.
	}

	@Override
	public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float delta) {
		super.extractRenderState(graphics, mouseX, mouseY, delta);
		Gfx g = Gfx.begin(graphics, width, height, MenuConfig.zoom / 100f);
		try {
			ui.begin(g, g.mx(mouseX), g.my(mouseY));
			ui.inert = join.open() || profiles.open();
			draw(g);
			ui.inert = false;
			if (join.open())
				join.render(g, x, y, WIDTH, HEIGHT);
			if (profiles.open()) profiles.draw(g);
			ui.finish();
		} finally {
			g.end();
		}
	}

	/** Zuletzt angezeigter Fehler vom Launcher (damit jeder nur einmal erscheint). */
	private static long errorShown;

	private void draw(Gfx g) {
		if (MenuData.lastErrorAt > errorShown) {
			errorShown = MenuData.lastErrorAt;
			notice(MenuData.errorText(MenuData.lastError), null, null);
		}
		g.fill(0, 0, g.width, g.height, Theme.SCRIM);
		x = (g.width - WIDTH) / 2;
		y = (g.height - HEIGHT) / 2;
		// Klick neben das Fenster schließt
		ui.hit(0, 0, g.width, g.height, this::onClose);
		ui.block(x, y, WIDTH, HEIGHT);

		g.shadow(x, y, WIDTH, HEIGHT, 18, 40, 30, 0.6F);
		g.box(x, y, WIDTH, HEIGHT, 18, Theme.WINDOW, Theme.WINDOW_LINE);

		header(g);
		g.hline(x, y + HEAD - 1, WIDTH, Theme.DIVIDER);

		// Inhalt (scrollbar)
		int top = y + HEAD;
		viewHeight = HEIGHT - HEAD - FOOT;
		ui.pushClip(x, top, WIDTH, viewHeight);
		int s = scroll[tab.ordinal()];
		int innerX = x + 20;
		int innerY = top + 18 - s;
		int innerW = WIDTH - 40;
		int innerH = viewHeight - 38;
		contentHeight = switch (tab) {
			case FRIENDS -> friends.render(g, innerX, innerY, innerW, innerH);
			case EMOTES -> emotes.render(g, innerX, innerY, innerW, innerH);
			case OVERLAY -> overlay.render(g, innerX, innerY, innerW, innerH);
			case CAPE -> cape.render(g, innerX, innerY, innerW, innerH);
			case SETTINGS -> settings.render(g, innerX, innerY, innerW);
			case KEYS -> keys.render(g, innerX, innerY, innerW, innerH);
		} + 38;
		ui.popClip();
		clampScroll();
		scrollbar(g, top);

		g.hline(x, y + HEIGHT - FOOT, WIDTH, Theme.DIVIDER);
		footer(g);
		noticeBar(g);
	}

	private void header(Gfx g) {
		int cy = y + 29;
		float end = x + 22;
		end += g.gradientText("Axo", end, cy, 22, Gfx.BOLD);
		g.textMid("Client", end, cy, 22, Gfx.SEMIBOLD, Theme.TEXT_STRONG);
		boolean online = MenuData.connected();
		g.dot(x + WIDTH - 202, cy, 8, online ? Theme.GREEN : Theme.YELLOW);
		g.textMid(online ? "Launcher verbunden" : "Launcher getrennt", x + WIDTH - 190, cy, 13, Gfx.MEDIUM, Theme.TEXT_DIM);
		int close = x + WIDTH - 50;
		if (ui.hover(close, cy - 17, 34, 34))
			g.rect(close, cy - 17, 34, 34, 8, Theme.BUTTON_HOVER);
		g.icon(Icons.CLOSE, close + 10, cy - 7, 14, Theme.TEXT);
		ui.hit(close, cy - 17, 34, 34, this::onClose);
		int step = (WIDTH - 32) / Tab.values().length;
		for (Tab t : Tab.values()) {
			int left = x + 16 + step * t.ordinal();
			int top = y + HEAD - 44;
			boolean active = t == tab;
			boolean hover = ui.hover(left, top, step, 43);
			if (hover) g.rect(left + 3, top, step - 6, 39, 7, Theme.PANEL);
			if (active) g.fill(left + 4, top + 40, step - 8, 3, Theme.TEXT_FROM);
			int count = t == Tab.FRIENDS && online ? requestCount() : t == Tab.KEYS ? KeysTab.count() : 0;
			String label = t.label + (count > 0 ? "  (" + count + ")" : "");
			g.textCentered(label, left + step / 2, top + 20, 14, Gfx.SEMIBOLD,
				active ? Theme.TEXT_FROM : hover ? Theme.TEXT : Theme.TEXT_DIM);
			ui.hit(left, top, step, 43, () -> select(t));
		}
	}

	@Override
	public void onClose() {
		if (previous == null) super.onClose();
		else Minecraft.getInstance().setScreenAndShow(previous);
	}

	private void footer(Gfx g) {
		int cy = y + HEIGHT - FOOT / 2;
		g.textMid("Esc   Zurück        Tab   Bereich wechseln", x + 22, cy, 13, Gfx.MEDIUM, Theme.TEXT_DIM);
		int left = x + WIDTH - 126;
		g.rect(left, cy - 16, 106, 32, 7, ui.hover(left, cy - 16, 106, 32) ? Theme.BUTTON_HOVER : Theme.BUTTON);
		g.textCentered("Zum Spiel", left + 53, cy, 13, Gfx.SEMIBOLD, Theme.TEXT);
		ui.hit(left, cy - 16, 106, 32, () -> { previous = null; onClose(); });
	}

	private void scrollbar(Gfx g, int top) {
		if (contentHeight <= viewHeight)
			return;
		int track = viewHeight - 12;
		int thumb = Math.max(30, track * viewHeight / contentHeight);
		int pos = (track - thumb) * scroll[tab.ordinal()] / Math.max(1, contentHeight - viewHeight);
		g.rect(x + WIDTH - 7, top + 6 + pos, 3, thumb, 2, 0x803A3A3A);
	}

	private void noticeBar(Gfx g) {
		if (notice == null || System.currentTimeMillis() > noticeUntil) {
			notice = null;
			return;
		}
		int cy = y + HEIGHT - 58 - 20;
		float tw = g.width(notice, 13, Gfx.REGULAR);
		int undoW = noticeUndo == null ? 0 : Math.round(g.width(noticeUndoLabel, 12.5F, Gfx.SEMIBOLD)) + 20 + 10;
		int w = 12 + 20 + 10 + Math.round(tw) + (noticeUndo == null ? 12 : 10 + undoW) ;
		int nx = x + (WIDTH - w) / 2;
		g.shadow(nx, cy - 20, w, 40, 10, 14, 12, 0.45F);
		g.box(nx, cy - 20, w, 40, 10, 0xFF333333, 0xFF404040);
		g.accent(nx + 12, cy - 10, 20, 20, 10);
		g.icon(Icons.CHECK_BOLD, nx + 17, cy - 5, 10, Theme.WHITE);
		g.textMid(notice, nx + 42, cy, 13, Gfx.REGULAR, Theme.TEXT);
		ui.block(nx, cy - 20, w, 40);
		if (noticeUndo != null) {
			int bx = nx + 42 + Math.round(tw) + 10;
			int bw = undoW - 10;
			if (ui.hover(bx, cy - 14, bw, 28))
				g.rect(bx, cy - 14, bw, 28, 7, Theme.BUTTON_HOVER);
			g.textMid(noticeUndoLabel, bx + 10, cy, 12.5F, Gfx.SEMIBOLD, Theme.ACCENT_TEXT);
			Runnable undo = noticeUndo;
			ui.hit(bx, cy - 14, bw, 28, () -> {
				undo.run();
				notice = null;
			});
		}
	}

	/** Hinweis unten im Fenster für 5 Sekunden, optional mit Rückgängig-Knopf. */
	void notice(String text, String undoLabel, Runnable undo) {
		notice = text;
		noticeUndoLabel = undoLabel;
		noticeUndo = undo;
		noticeUntil = System.currentTimeMillis() + 5000;
	}

	int requestCount() {
		int n = MenuData.INVITES.size();
		for (MenuData.Friend f : MenuData.FRIENDS)
			if (f.incoming())
				n++;
		return n;
	}

	void select(Tab t) {
		emotes.cancelDrag();
		keys.cancel();
		if (tab == Tab.OVERLAY) overlay.closed();
		// Nochmal auf "Overlay": zurück zur Liste
		if (t == Tab.OVERLAY && tab == Tab.OVERLAY && overlay.detail.open()) {
			overlay.detail.close();
			resetScroll();
		}
		tab = t;
		lastTab = t;
	}

	private void clampScroll() {
		int max = Math.max(0, contentHeight - viewHeight);
		int i = tab.ordinal();
		scroll[i] = Math.max(0, Math.min(max, scroll[i]));
	}

	// ---------- Eingabe ----------

	private Gfx measure() {
		return Gfx.measure(width, height, MenuConfig.zoom / 100f);
	}

	@Override
	public boolean mouseClicked(MouseButtonEvent event, boolean doubled) {
		Gfx g = measure();
		int mx = g.mx(event.x()), my = g.my(event.y());
		if (event.button() == InputConstants.MOUSE_BUTTON_RIGHT && join.open()) {
			join.close();
			return true;
		}
		if (tab == Tab.KEYS && keys.mouseClicked(event.button()))
			return true;
		if (event.button() != InputConstants.MOUSE_BUTTON_LEFT)
			return true;
		ui.click(mx, my);
		return true;
	}

	@Override
	public boolean mouseDragged(MouseButtonEvent event, double dx, double dy) {
		ui.dragTo(measure().mx(event.x()));
		return true;
	}

	@Override
	public boolean mouseReleased(MouseButtonEvent event) {
		if (tab == Tab.EMOTES && event.button() == InputConstants.MOUSE_BUTTON_LEFT) {
			Gfx g = measure();
			emotes.release(g.mx(event.x()), g.my(event.y()));
		}
		ui.release();
		return true;
	}

	@Override
	public boolean mouseScrolled(double mouseX, double mouseY, double horizontal, double vertical) {
		if (join.open() || profiles.open())
			return true;
		if (tab == Tab.CAPE) {
			cape.scroll(vertical);
			return true;
		}
		scroll[tab.ordinal()] -= (int) Math.round(vertical * 40);
		clampScroll();
		return true;
	}

	@Override
	public boolean keyPressed(KeyEvent event) {
		if (profiles.open()) { profiles.key(event); return true; }
		// Neu belegen: der nächste Tastendruck gehört der Belegung, auch Esc (bricht ab) und Tab
		if (tab == Tab.KEYS && keys.keyPressed(event))
			return true;
		if (event.isEscape()) {
			if (join.open())
				join.close();
			else if (tab == Tab.OVERLAY && overlay.detail.open()) {
				overlay.detail.close();
				resetScroll();
			} else
				onClose();
			return true;
		}
		if (Keys.menu != null && Keys.menu.matches(event) && !join.open()) {
			onClose();
			return true;
		}
		if (event.isCycleFocus() && !join.open()) {
			Tab[] all = Tab.values();
			select(all[Math.floorMod(tab.ordinal() + (event.hasShiftDown() ? -1 : 1), all.length)]);
			return true;
		}
		return super.keyPressed(event);
	}

	@Override
	public boolean charTyped(CharacterEvent event) {
		if (profiles.open()) profiles.type(event.codepoint());
		return true;
	}

	@Override
	public boolean isPauseScreen() {
		return false;
	}

	@Override
	public void removed() {
		profiles.close();
		overlay.closed();
		super.removed();
	}

	// ---------- Gemeinsame Bausteine der Tabs ----------

	/** Abschnittsüberschrift: 11 px, Großbuchstaben, gesperrt. */
	static void heading(Gfx g, String text, int x, float cy) {
		g.textMid(text.toUpperCase(java.util.Locale.GERMAN), x, cy, 11, Gfx.SEMIBOLD, Theme.MUTED_3, 0.7F);
	}

	/** Hauptknopf mit Verlauf; gibt die Breite zurück. */
	int primary(Gfx g, String label, Icons.Icon icon, int bx, int by, int h, int padX, int radius, float size, boolean enabled, Runnable action) {
		float tw = g.width(label, size, Gfx.SEMIBOLD);
		int iw = icon == null ? 0 : 13 + 7;
		int w = Math.round(tw) + iw + 2 * padX;
		boolean hover = enabled && ui.hover(bx, by, w, h);
		if (enabled)
			g.shadow(bx, by, w, h, radius, 6, 4, 0.25F);
		int from = enabled ? Theme.ACCENT_FROM : Theme.alpha(Theme.ACCENT_FROM, 0.45F);
		int to = enabled ? Theme.ACCENT_TO : Theme.alpha(Theme.ACCENT_TO, 0.45F);
		if (hover) {
			from = Theme.mix(from, 0xFFFFFFFF, 0.12F);
			to = Theme.mix(to, 0xFFFFFFFF, 0.12F);
		}
		g.gradient(bx, by, w, h, radius, from, to);
		int fg = enabled ? Theme.WHITE : Theme.alpha(Theme.WHITE, 0.6F);
		if (icon != null)
			g.icon(icon, bx + padX, by + (h - 13) / 2.0F, 13, fg);
		g.textMid(label, bx + padX + iw, by + h / 2.0F, size, Gfx.SEMIBOLD, fg);
		if (enabled && action != null)
			ui.hit(bx, by, w, h, action);
		return w;
	}

	/** Grauer Knopf; gibt die Breite zurück. */
	int ghost(Gfx g, String label, Icons.Icon icon, int bx, int by, int h, int padX, int radius, float size, int bg, int fg, int weight,
			  Runnable action) {
		float tw = g.width(label, size, weight);
		int iw = icon == null ? 0 : 14 + 8;
		int w = Math.round(tw) + iw + 2 * padX;
		boolean enabled = action != null;
		boolean hover = enabled && ui.hover(bx, by, w, h);
		g.rect(bx, by, w, h, radius, hover ? Theme.BUTTON_HOVER : enabled ? bg : Theme.alpha(bg, 0.55F));
		int color = enabled ? fg : Theme.alpha(fg, 0.45F);
		if (icon != null)
			g.icon(icon, bx + padX, by + (h - 14) / 2.0F, 14, color);
		g.textMid(label, bx + padX + iw, by + h / 2.0F, size, weight, color);
		if (enabled)
			ui.hit(bx, by, w, h, action);
		return w;
	}

	/** Zeilenumbruch nach Wörtern. */
	static List<String> wrap(Gfx g, String text, float size, int weight, float maxWidth) {
		List<String> lines = new ArrayList<>();
		StringBuilder line = new StringBuilder();
		for (String word : text.split(" ")) {
			String candidate = line.isEmpty() ? word : line + " " + word;
			if (g.width(candidate, size, weight) > maxWidth && !line.isEmpty()) {
				lines.add(line.toString());
				line = new StringBuilder(word);
			} else
				line = new StringBuilder(candidate);
		}
		if (!line.isEmpty())
			lines.add(line.toString());
		return lines;
	}

	/** Mehrzeiliger Text ab y (Oberkante), Zeilenhöhe lineHeight; gibt die Höhe zurück. */
	static int paragraph(Gfx g, String text, int px, int py, float maxWidth, float size, int weight, int color, float lineHeight, boolean center) {
		List<String> lines = wrap(g, text, size, weight, maxWidth);
		for (int i = 0; i < lines.size(); i++) {
			float cy = py + lineHeight * i + lineHeight / 2;
			if (center)
				g.textCentered(lines.get(i), px + maxWidth / 2, cy, size, weight, color);
			else
				g.textMid(lines.get(i), px, cy, size, weight, color);
		}
		return Math.round(lines.size() * lineHeight);
	}

	/** Lade-Kreis (Durchmesser size) um (cx, cy). */
	static void spinner(Gfx g, int cx, int cy, int size) {
		long t = System.currentTimeMillis();
		int dots = 12;
		float r = size / 2.0F - 2;
		for (int i = 0; i < dots; i++) {
			double a = Math.PI * 2 * i / dots + (t % 800) / 800.0 * Math.PI * 2;
			float strength = (float) i / dots;
			int d = Math.max(2, size / 9);
			g.dot(Math.round(cx + (float) Math.cos(a) * r), Math.round(cy + (float) Math.sin(a) * r), d,
				Theme.mix(0xFF3A3A3A, 0xFFE07AD8, strength));
		}
	}

	/** Für "Erneut verbinden": Sekunden bis zum nächsten automatischen Versuch. */
	static int retryInSeconds() {
		long at = AxoLink.retryAt();
		return at <= 0 ? 0 : (int) Math.max(0, Math.ceil((at - System.currentTimeMillis()) / 1000.0));
	}
}
