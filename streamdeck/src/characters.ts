// The same 80 characters, in the same order, as in Agent Keys for the MX Creative Keypad.
// The names are saved in the settings of the user, so do not change them.
export const shapes = ["capsule", "cloud", "diamond", "triangle", "circle", "square", "hexagon", "pentagon", "pebble", "squircle"];
export const colours = ["violet", "green", "orange", "blue", "red", "pink", "turquoise", "amber"];

/** Each character once. The next one always has another shape and another colour. */
export const queue = Array.from({ length: 80 }, (_, i) => `${shapes[i % 10]}-${colours[(i + Math.floor(i / 40)) % 8]}`);
