import { build } from "esbuild";
import { fileURLToPath } from "node:url";
import { copyFile } from "node:fs/promises";
const dir = fileURLToPath(new URL(".", import.meta.url));
const target = process.env.MZANSI_PHASE2_TEST === "1" ? "soc-qa" : "release-dev";
const output = new URL(`../Api/bin/${target}/wwwroot/`, import.meta.url);
await build({ absWorkingDir: dir, entryPoints:["main.jsx"], bundle:true, loader:{".ttf":"file"}, assetNames:"type/[name]-[hash]", minify:true, outfile:fileURLToPath(new URL("app.js",output)) });
await copyFile(new URL("./index.html",import.meta.url), new URL("index.html",output));
