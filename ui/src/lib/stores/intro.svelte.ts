/**
 * Einmalige Startanimation der Titelleiste. Die Leiste gibt es mehrmals (Ladebildschirm, Willkommen, Launcher):
 * leuchten soll sie nur einmal pro Start, sobald die eigentliche Oberfläche steht. Jede spätere Leiste startet
 * gleich im fertigen Zustand.
 */
class Intro {
  titlebarLit = $state(false);
}

export const intro = new Intro();
