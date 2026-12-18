import { fileURLToPath, URL } from "node:url";
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import fs from "node:fs";
import child_process from "node:child_process";

// dev HTTPS uses the ASP.NET Core dev certificate, exported once to this folder
const certFile = "arenaboost.client.pem";
const keyFile = "arenaboost.client.key";

function devHttps() {
  if (!fs.existsSync(certFile) || !fs.existsSync(keyFile)) {
    const r = child_process.spawnSync("dotnet",
      ["dev-certs", "https", "--export-path", certFile, "--format", "Pem", "--no-password"],
      { stdio: "inherit" });
    if (r.status !== 0) throw new Error("Could not create dev certificate.");
  }
  return { key: fs.readFileSync(keyFile), cert: fs.readFileSync(certFile) };
}

const target = "http://localhost:5059";

export default defineConfig(({ command }) => ({
  plugins: [react()],
  resolve: { alias: { "@": fileURLToPath(new URL("./src", import.meta.url)) } },
  // production builds (CI) don't need the certificate
  server: command === "serve"
    ? {
        port: 5173,
        strictPort: true,
        proxy: { "^/api": { target, secure: false } },
        // the API answers cross-origin checks itself; Vite's own answer refuses the sandboxed 3D preview (elite-set.html)
        cors: false,
        https: devHttps(),
      }
    : undefined,
}));
