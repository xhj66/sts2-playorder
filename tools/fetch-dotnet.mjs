// Downloads a portable .NET 9 SDK for Windows x64 into .dotnet-sdk.zip.
// Resumable: if the CDN closes the connection early, retries with a Range request.
// Usage: node tools/fetch-dotnet.mjs [rootDir]
import fs from "node:fs";
import fsp from "node:fs/promises";
import path from "node:path";

const root = path.resolve(process.argv[2] ?? ".");
const zipPath = path.join(root, ".dotnet-sdk.zip");
const metaPath = path.join(root, ".dotnet-sdk-version");

const META_URL = "https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/9.0/releases.json";
const IDLE_TIMEOUT_MS = 90_000;
const MAX_ATTEMPTS = 40;

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

async function pickSdk() {
  const resp = await fetch(META_URL, { signal: AbortSignal.timeout(60_000) });
  if (!resp.ok) throw new Error(`metadata HTTP ${resp.status}`);
  const meta = await resp.json();
  for (const rel of meta.releases ?? []) {
    const sdk = rel.sdk;
    if (!sdk?.version) continue;
    const file = (sdk.files ?? []).find(
      (f) => f.rid === "win-x64" && typeof f.url === "string" && f.url.endsWith(".zip")
    );
    if (file) return { version: sdk.version, url: file.url, size: Number(file.size ?? 0) };
  }
  throw new Error("no win-x64 sdk zip found");
}

async function downloadOnce(url, expectedSize) {
  let have = 0;
  try {
    have = (await fsp.stat(zipPath)).size;
  } catch {
    have = 0;
  }
  if (expectedSize > 0 && have >= expectedSize) return have;

  const headers = {};
  if (have > 0) headers["Range"] = `bytes=${have}-`;
  const controller = new AbortController();
  let idle = setTimeout(() => controller.abort(new Error("idle timeout")), IDLE_TIMEOUT_MS);
  const bump = () => {
    clearTimeout(idle);
    idle = setTimeout(() => controller.abort(new Error("idle timeout")), IDLE_TIMEOUT_MS);
  };

  const resp = await fetch(url, { headers, signal: controller.signal });
  if (!(resp.status === 200 || resp.status === 206)) {
    clearTimeout(idle);
    throw new Error(`download HTTP ${resp.status}`);
  }
  if (resp.status === 200 && have > 0) {
    // Server ignored Range: restart from zero.
    have = 0;
    await fsp.truncate(zipPath, 0);
  }

  const out = fs.createWriteStream(zipPath, { flags: "a" });
  try {
    for await (const chunk of resp.body) {
      bump();
      if (!out.write(chunk)) await new Promise((r) => out.once("drain", r));
      have += chunk.length;
    }
  } finally {
    clearTimeout(idle);
    await new Promise((res, rej) => out.end((e) => (e ? rej(e) : res())));
  }
  return have;
}

async function main() {
  const sdk = await pickSdk();
  console.log(`SDK ${sdk.version} (${(sdk.size / 1048576).toFixed(1)} MiB) -> ${sdk.url}`);
  await fsp.writeFile(metaPath, sdk.version + "\n", "utf8");

  let have = 0;
  for (let attempt = 1; attempt <= MAX_ATTEMPTS; attempt++) {
    try {
      have = await downloadOnce(sdk.url, sdk.size);
      console.log(`attempt ${attempt}: ${(have / 1048576).toFixed(1)} MiB`);
      if (sdk.size === 0 || have >= sdk.size) {
        console.log("download complete");
        return;
      }
    } catch (e) {
      console.log(`attempt ${attempt} failed: ${e.message}`);
      try {
        have = (await fsp.stat(zipPath)).size;
      } catch {
        have = 0;
      }
    }
    if (sdk.size > 0 && have >= sdk.size) {
      console.log("download complete");
      return;
    }
    await sleep(1500);
  }
  throw new Error("download did not complete after retries");
}

main().catch((e) => {
  console.error("fetch-dotnet failed:", e.message);
  process.exit(1);
});
