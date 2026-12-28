// Which words fit on a key. The same rules as in Agent Keys for the MX Creative Keypad: nobody should approve what they cannot read.
const segments = new Intl.Segmenter();
const elements = (text: string) => [...segments.segment(text)].map((part) => part.segment);
const isEmoji = (element: string) => /[\uFE0F\u20E3\u{1F000}-\u{1FFFF}]|\p{So}/u.test(element);
const hidden = /[\p{Cc}\p{Cf}\p{Co}\p{Cn}\p{Zl}\p{Zp}]/u;
const rightToLeft = /[\u0590-\u08FF\uFB1D-\uFDFF\uFE70-\uFEFF]/;

/** False when a key would show less than the text has, or in another order. */
export const canShowAll = (text: string) => !hidden.test(text.replace(/[\n\r\t]/g, "")) && !rightToLeft.test(text) && !elements(text).some(isEmoji);

/** Without emoji and marks that nobody sees, with single spaces. Lines stay. */
export const readable = (text: string) =>
	text
		.split(/\r\n|\r|\n/)
		.map((line) => elements([...line].filter((letter) => /\s/.test(letter) || !hidden.test(letter)).join("")).filter((element) => !isEmoji(element)).join("").split(/\s+/).filter(Boolean).join(" "))
		.filter(Boolean)
		.join("\n");

/** Width in units of the font size, a little more than the real one. */
function widthOf(element: string): number {
	const code = element.codePointAt(0)!;
	if (code >= 0x1100 && (code < 0x2000 || code > 0x2e7f)) return 1.15;
	const letter = String.fromCodePoint(code);
	if ("iljI.,:;'|! íì".includes(letter)) return 0.3;
	if ("ftr()-/ł".includes(letter)) return 0.41;
	if ("mwMW@%…—".includes(letter)) return 1.02;
	return /\p{Lu}/u.test(letter) ? 0.75 : 0.575;
}

/** Lines of at most this width. No letter is lost: a long word goes on in the next line. */
export function wrap(text: string, width: number): string[] {
	const lines: string[] = [];
	for (const part of text.replace(/\t/g, "    ").split(/\r\n|\r|\n/)) {
		let line: string[] = [];
		for (const element of elements(part)) {
			if (line.length > 0 && [...line, element].reduce((sum, item) => sum + widthOf(item), 0) > width) {
				if (element === " ") {
					lines.push(line.join(""));
					line = [];
					continue;
				}
				const space = line.lastIndexOf(" ");
				lines.push(line.slice(0, space > 0 ? space : undefined).join(""));
				line = space > 0 ? line.slice(space + 1) : [];
			}
			line.push(element);
		}
		if (line.length > 0) lines.push(line.join(""));
	}
	return lines;
}
