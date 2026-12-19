import { build } from "esbuild";

const production = process.env.NODE_ENV === "production";
const base = { bundle: true, minify: production, sourcemap: !production };

try {
  await Promise.all([
    build({
      ...base,
      platform: "node",
      format: "cjs",
      target: "node20",
      entryPoints: ["./src/host/extension.ts"],
      outfile: "./dist/extension.cjs",
      external: ["vscode"],
    }),
    build({
      ...base,
      platform: "browser",
      format: "iife",
      target: "es2022",
      entryPoints: ["./src/webview/main.ts"],
      outfile: "./dist/webview.js",
    }),
    build({
      ...base,
      platform: "browser",
      format: "iife",
      target: "es2022",
      entryPoints: ["./src/webview/map.ts"],
      outfile: "./dist/map.js",
    }),
  ]);
} catch {
  process.exit(1);
}
