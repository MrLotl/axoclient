import de.axoclient.mod.hud.*;
import java.nio.file.*;
import java.util.*;

/** Mit einer gebauten Mod-JAR und Gson im Klassenpfad ohne Minecraft ausführbar. */
public class HudSmoke implements HudPainter {
	private final List<String> labels = new ArrayList<>();
	private final Map<HudModule, String> texts = Map.of(HudModule.FPS, "75 FPS", HudModule.COORDS, "SECRET");
	public int textWidth(String value) { return value.length() * 6; }
	public void text(String value, int x, int y, int color, boolean shadow) { labels.add(value); }
	public void fill(int x, int y, int width, int height, int color) {}
	public void push(int x, int y, float scale) {}
	public void pop() {}
	public boolean hasEquipment(int slot) { return false; }
	public void equipment(int slot, int x, int y) {}
	public String durability(int slot) { return null; }

	public static void main(String[] args) throws Exception {
		Path instance = Files.createTempDirectory("axo-hud-test");
		try {
			new HudSmoke().test(instance);
		} finally {
			try (var paths = Files.walk(instance)) {
				for (Path path : paths.sorted(Comparator.reverseOrder()).toList()) Files.delete(path);
			}
		}
	}

	private void test(Path instance) {
		HudConfig config = HudConfig.load(instance);
		config.streamerMode = true;
		config.save();
		config = HudConfig.load(instance);
		assert config.streamerMode && !config.isEnabled(HudModule.COORDS);
		assert config.get(HudModule.COORDS).enabled;
		HudEditor editor = new HudEditor(config, false);
		for (int width : new int[]{320, 640, 1024}) {
			int height = width * 3 / 4;
			labels.clear();
			editor.render(this, texts, width, height, 0, 0);
			assert labels.contains("Layout bearbeiten") && !labels.contains("SECRET") : labels;
			int x = width / 2;
			int y = Math.round(Math.max(0, (height - 330) / 2f) + (width == 320 ? 37 : 36));
			editor.mouseDown(this, texts, width, height, x, y);
			labels.clear();
			editor.render(this, texts, width, height, x, y);
			assert labels.contains("Launcher nicht verbunden") : labels;
			editor.mouseDown(this, texts, width, height, x - Math.min(165, width / 3), y);
		}
		editor.startEditing();
		editor.mouseDown(this, texts, 640, 480, 182, 458);
		assert config.grid;
		assert editor.keyPressed(256);
		assert !config.grid;
		editor.startEditing();
		editor.mouseDown(this, texts, 640, 480, 182, 458);
		editor.mouseDown(this, texts, 640, 480, 434, 458);
		editor.close();
		assert HudConfig.load(instance).grid;
		var shortcuts = new HudKeys.Shortcuts();
		List<Boolean> opens = new ArrayList<>();
		for (String key : List.of("key.keyboard.k", "key.keyboard.k", "", "key.keyboard.right.shift"))
			shortcuts.poll(config, key::equals, true, opens::add);
		assert opens.equals(List.of(false, true));
		System.out.println("HUD smoke OK");
	}
}
