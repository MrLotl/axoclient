package de.axoclient.mod;

import de.axoclient.mod.hud.HudEditor;
import net.minecraft.client.gui.DrawContext;
import net.minecraft.client.gui.screen.Screen;
import net.minecraft.client.util.InputUtil;
import net.minecraft.text.Text;

/** Auswahlmenü für die Anzeigen: rechts ein- und ausschalten, im Bild mit der Maus verschieben. */
public class HudScreen extends Screen {
	private final HudEditor editor = new HudEditor(AxoHud.config());

	private final Screen previous;

	public HudScreen(boolean edit) {
		this();
		if (edit) editor.startEditing();
	}

	public HudScreen() {
		this(null);
	}

	public HudScreen(Screen previous) {
		super(Text.literal("AxoClient"));
		this.previous = previous;
	}

	@Override
	public void render(DrawContext context, int mouseX, int mouseY, float delta) {
		super.render(context, mouseX, mouseY, delta);
		editor.render(new AxoHud.Painter(context), AxoHud.texts(), width, height, mouseX, mouseY);
	}

	@Override
	public boolean mouseClicked(double mouseX, double mouseY, int button) {
		if (button == 1) {
			editor.rightClick(new AxoHud.Painter(null), AxoHud.texts(), width, height,
				(int) mouseX, (int) mouseY);
			return true;
		}
		if (button == 0 && editor.mouseDown(new AxoHud.Painter(null), AxoHud.texts(), width, height,
				(int) mouseX, (int) mouseY)) {
			close();
			return true;
		}
		return button == 0 || super.mouseClicked(mouseX, mouseY, button);
	}

	@Override
	public boolean mouseDragged(double mouseX, double mouseY, int button, double deltaX, double deltaY) {
		if (button == 0)
			editor.mouseDrag(new AxoHud.Painter(null), AxoHud.texts(), width, height, (int) mouseX, (int) mouseY);
		return button == 0 || super.mouseDragged(mouseX, mouseY, button, deltaX, deltaY);
	}

	@Override
	public boolean mouseReleased(double mouseX, double mouseY, int button) {
		if (button == 0)
			editor.mouseUp();
		return button == 0 || super.mouseReleased(mouseX, mouseY, button);
	}

	@Override
	public boolean mouseScrolled(double mouseX, double mouseY, double horizontalAmount, double verticalAmount) {
		editor.mouseScrolled(width, height, (int) mouseX, (int) mouseY, verticalAmount);
		return true;
	}

	@Override
	public boolean charTyped(char chr, int modifiers) {
		return editor.charTyped(chr) || super.charTyped(chr, modifiers);
	}

	@Override
	public boolean keyPressed(int keyCode, int scanCode, int modifiers) {
		return editor.keyPressed(keyCode, InputUtil.fromKeyCode(keyCode, scanCode).getTranslationKey())
			|| super.keyPressed(keyCode, scanCode, modifiers);
	}

	@Override
	public void close() {
		editor.close();
		if (previous != null && client != null) client.setScreen(previous);
		else super.close();
	}

	/** Das Spiel soll weiterlaufen, damit FPS und Ping sich beim Einstellen aktualisieren. */
	@Override
	public boolean shouldPause() {
		return false;
	}
}
