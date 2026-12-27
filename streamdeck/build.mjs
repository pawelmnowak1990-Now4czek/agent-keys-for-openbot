// Builds the plugin into its .sdPlugin folder. Does not install it.
import { build } from "esbuild";
import { copyFileSync, readFileSync, writeFileSync } from "node:fs";
const plugin = "com.pawelnowakecommerce.agent-keys-openbot.sdPlugin/";
const bin = `${plugin}bin/`;
await build({
	entryPoints: ["src/plugin.ts"], outfile: `${bin}plugin.js`, bundle: true, platform: "node", format: "esm", target: "node24", minify: false, legalComments: "inline",
	banner: { js: 'import { createRequire } from "node:module"; const require = createRequire(import.meta.url);' },
});
await build({ entryPoints: ["src/openbot.ts", "src/team.ts"], outdir: "dist", bundle: true, platform: "node", format: "esm", target: "node24", logLevel: "error" });
copyFileSync("node_modules/@resvg/resvg-wasm/index_bg.wasm", `${bin}resvg.wasm`);
writeFileSync(`${bin}package.json`, '{ "type": "module" }\n');
for (const file of ["LICENSE", "THIRD-PARTY.md"]) copyFileSync(file, plugin + file);
const packages = ["@elgato/streamdeck", "@elgato/utils", "@elgato/schemas", "@streamdeck/core", "ws", "zod"];
writeFileSync(`${plugin}LICENSES.txt`, packages.map((name) => `${name}\n\n${readFileSync(`node_modules/${name}/LICENSE`, "utf8").trim()}\n`).join("\n----------\n\n"));
