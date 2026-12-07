---
name: dotnet-react-postgres-site
description: Scaffold a new website: ASP.NET Core 10 (LTS) API + React/Vite SPA + PostgreSQL (no Redis), deployed by GitHub Actions to a systemd service behind Nginx and Cloudflare.
---

# New website: .NET + React + PostgreSQL

Use this when the user wants to start a new website on this stack: a .NET API backed by PostgreSQL that serves a React SPA from the same process, deployed to a small Ubuntu VPS behind Cloudflare.

Deliberately kept simple:
- **No Redis.** PostgreSQL is the only data store.
- **No external API polling and no background jobs.** The site's data comes from its own users and its own API. There's no API client project, no `BackgroundService`, and no hosted services. If a later feature needs scheduled work, that's a separate decision, not part of this scaffold.

**LTS only.** Wherever a project publishes LTS releases (.NET, Node.js, Ubuntu), use the newest LTS, never STS or Current releases. Libraries with no LTS line (React, Vite, NuGet/npm packages) use the newest stable version that supports the LTS runtime. NuGet packages that ship with .NET stay on the 10.x line to match .NET 10.

Before starting, ask once for:
- the project name (PascalCase for .NET, kebab-case for the client folder)
- what the site stores (the first entity or two to model)
- the domain
- the server (default: a small Ubuntu LTS VPS, such as AWS Lightsail)

Use the defaults below for everything else. In the snippets, `<Name>` means the PascalCase name and `<name>` means the lowercase one.

## Versions (LTS, checked Dec 2026)

Before pinning, re-check each version with `npm view <pkg> version` or NuGet. Prefer `@latest` / the newest stable version when installing.

| Piece | Version | Notes |
|---|---|---|
| .NET SDK, ASP.NET Core, EF Core | 10.0 (`net10.0`) | Current LTS (3 years of support). Don't use .NET 11: it's STS. Move to .NET 12, the next LTS, when it ships |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | Newest on the 10.x line. 11.x targets .NET 11 |
| Microsoft.EntityFrameworkCore.Design | 10.0.15 | |
| NSwag.AspNetCore, NSwag.MSBuild | 14.8.0 | Use the `Net100` runtime (`$(NSwagExe_Net100)`) |
| Serilog.AspNetCore | 10.0.0 | Matches .NET 10. One package covers hosting, config and console output |
| PostgreSQL | 19 (`postgres:19` image) | Postgres has no LTS line: every major gets 5 years of fixes, so the newest major is the longest-supported one |
| Node.js | 26 | Active LTS since Oct 2026. Never use a Current release |
| Vite / @vitejs/plugin-react | 8.4.x / 6.3.x | The plugin's peer dependency is `vite ^8` |
| React, react-dom | 19.3.x | |
| react-router | 8.5.x | Needs Node 22.22+ and React 19.2.7+. ESM-only, and `react-router-dom` is gone: import from `react-router` |
| tailwindcss, @tailwindcss/postcss | 4.3.x | |
| TypeScript | **~6.0 (pinned)** | 7.0.2 is `latest`, but typescript-eslint 8.74 only accepts `<6.1.0`, so npm fails with ERESOLVE. Move to 7 once typescript-eslint supports it |
| ESLint / typescript-eslint | 10.16.x / 8.74.x | |
| @radix-ui/themes | 3.3.x | |
| recharts | 3.11.x | Ships its own types; no `@types/recharts` |
| GitHub Actions | `checkout@v7`, `setup-dotnet@v6`, `setup-node@v7` | |

**Deliberately not included:**
- Redis (StackExchange.Redis): Postgres is the only store.
- Swashbuckle: NSwag already produces the OpenAPI document and Swagger UI.
- External API clients, rate limiters and hosted/background services: the site serves its own data only.
- Add other libraries only when a feature needs them.

## Architecture

```
<Name>.sln
├─ <Name>.Server/          ASP.NET Core: controllers, services, EF Core; serves the SPA
├─ <name>.client/          Vite + React + TS SPA, built into Server's wwwroot on publish
├─ deploy/                 systemd unit, remote-deploy.sh, README for one-time server setup
├─ docker-compose.yml      Postgres (local dev and production)
├─ .env.example
└─ .github/workflows/deploy.yml
```

How a request flows: browser → Cloudflare → Nginx :443 → Kestrel `127.0.0.1:5000` → controller → service → EF Core → Postgres.

Patterns to follow:
1. **Thin controllers.** Use `[ApiController][Route("api/[controller]")]`, call a single service, and on an exception log it and return 500.
2. **Services own data access.** Controllers never touch the `DbContext`. Use one scoped service per area (`ItemService`, `ProfileService`, …) so each table has exactly one class that reads and writes it.
3. **EF Core through `AddDbContext` (scoped).** With no background jobs or singletons touching the database, there's no need for `AddDbContextFactory`. Apply migrations on startup, but skip them when `ASPNETCORE_ENVIRONMENT=NSWAG` so client generation doesn't need a database.
4. **Generated API client.** NSwag generates the TypeScript fetch client from the controllers into `client/src/clients/`. The SPA calls the API only through that client.
5. **One process serves the SPA,** using `UseDefaultFiles`, `UseStaticFiles` and `MapFallbackToFile("/index.html")`. In dev, Vite serves `https://localhost:5173` with a cert from `dotnet dev-certs` and proxies `/api` to the backend.
6. **Logging:** Serilog to the console, where journald picks it up. Override `Microsoft.AspNetCore` to Warning; otherwise it writes about 7 lines per request.
7. **No secrets in git.**
   - Local: `.env` for compose, `dotnet user-secrets` for the app.
   - Production: `/etc/<name>/<name>.env` (mode 600), read by both systemd and compose.
   - Never token-replace secrets into appsettings.json in CI.

## Postgres as the only data store

Postgres holds everything. Model data as real tables with EF Core, and add indexes that match the main queries (for example `(user_id, created_at)` for a per-user history). Use `jsonb` columns for data that's naturally a document.

If a hot read ever needs caching, use the in-process `IMemoryCache` (`builder.Services.AddMemoryCache()`). Don't add Redis.

## Steps

Track these as a task list.

### 1. Scaffold

```bash
dotnet new sln -n <Name>
dotnet new webapi -n <Name>.Server --use-controllers -f net10.0
dotnet sln add <Name>.Server
npm create vite@latest <name>.client -- --template react-ts
dotnet tool install --global dotnet-ef
```

Delete the template's WeatherForecast files. In `Properties/launchSettings.json`, keep only an `http` profile on `http://localhost:5059`, which the Vite proxy targets.

### 2. Server project file

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <SpaRoot>..\<name>.client\</SpaRoot>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="10.0.4" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.15">
      <PrivateAssets>all</PrivateAssets>
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
    </PackageReference>
    <PackageReference Include="NSwag.AspNetCore" Version="14.8.0" />
    <PackageReference Include="NSwag.MSBuild" Version="14.8.0" PrivateAssets="all" />
    <PackageReference Include="Serilog.AspNetCore" Version="10.0.0" />
  </ItemGroup>

  <!-- Debug builds on a dev machine regenerate the TypeScript client -->
  <Target Name="NSwag" AfterTargets="Build" Condition="'$(Configuration)' == 'Debug' AND '$(CI)' != 'true'">
    <Exec Command="$(NSwagExe_Net100) run nswag.json" />
  </Target>

  <!-- publish builds the SPA and ships dist/ as wwwroot/ -->
  <Target Name="PublishClient" AfterTargets="ComputeFilesToPublish">
    <Exec WorkingDirectory="$(SpaRoot)" Command="npm ci" />
    <Exec WorkingDirectory="$(SpaRoot)" Command="npm run build" />
    <ItemGroup>
      <DistFiles Include="$(SpaRoot)dist\**" />
      <ResolvedFileToPublish Include="@(DistFiles->'%(FullPath)')" Exclude="@(ResolvedFileToPublish)">
        <RelativePath>wwwroot\%(RecursiveDir)%(FileName)%(Extension)</RelativePath>
        <CopyToPublishDirectory>PreserveNewest</CopyToPublishDirectory>
        <ExcludeFromSingleFile>true</ExcludeFromSingleFile>
      </ResolvedFileToPublish>
    </ItemGroup>
  </Target>
</Project>
```

This MSBuild target replaces Visual Studio's `.esproj` + SpaProxy setup, so the build doesn't depend on an IDE.

### 3. Program.cs

```csharp
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
var isNswag = builder.Environment.IsEnvironment("NSWAG");

builder.Services.AddSerilog((services, lc) => lc
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddControllers();
builder.Services.AddOpenApiDocument(d => d.Title = "<Name> API");   // NSwag
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")));
builder.Services.AddScoped<ItemService>();

var app = builder.Build();

// bring the database up to the latest migration; NSwag only needs the controllers, not a database
if (!isNswag)
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
}

// Nginx terminates TLS, so trust its X-Forwarded-* headers (loopback is trusted by default)
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});
app.UseDefaultFiles();
app.UseStaticFiles();
if (app.Environment.IsDevelopment())
{
    app.UseOpenApi();
    app.UseSwaggerUi();
}
app.MapControllers();
app.MapGet("/healthz", async (AppDbContext db) =>
    await db.Database.CanConnectAsync() ? Results.Ok() : Results.StatusCode(503))
    .ExcludeFromDescription();
app.MapFallbackToFile("/index.html");
app.Run();
```

Leave out `UseHttpsRedirection`. Kestrel listens on plain HTTP on loopback, and Nginx and Cloudflare handle HTTPS.

Put the Serilog settings (`MinimumLevel` and so on) in `appsettings.json`. Keep connection strings and other secrets out of it.

### 4. Data layer

Replace `Item` with the entities the user named.

```csharp
public class Item
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Item> Items => Set<Item>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Item>(e =>
        {
            e.ToTable("items");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => x.CreatedAt);
        });
    }
}
```

Create the first migration with `dotnet ef migrations add Initial -p <Name>.Server`. Npgsql makes `long Id` an identity column by default.

### 5. Service and controller

```csharp
using Microsoft.EntityFrameworkCore;

// the only class that reads and writes the items table
public class ItemService(AppDbContext db)
{
    public Task<List<Item>> GetRecent(int count) =>
        db.Items.AsNoTracking().OrderByDescending(i => i.CreatedAt).Take(count).ToListAsync();

    public async Task<Item> Add(string name)
    {
        var item = new Item { Name = name, CreatedAt = DateTimeOffset.UtcNow };
        db.Items.Add(item);
        await db.SaveChangesAsync();
        return item;
    }
}
```

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class ItemController(ItemService items, ILogger<ItemController> logger) : ControllerBase
{
    [HttpGet("GetRecent")]
    public async Task<ActionResult<List<Item>>> GetRecent(int count = 20)
    {
        try
        {
            return Ok(await items.GetRecent(Math.Clamp(count, 1, 100)));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load items");
            return StatusCode(500, "An error occurred while processing your request.");
        }
    }
}
```

The action names become the generated TypeScript client's method names (`new ItemClient().getRecent(20)`).

### 6. NSwag (`<Name>.Server/nswag.json`)

```json
{
  "runtime": "Net100",
  "documentGenerator": {
    "aspNetCoreToOpenApi": {
      "project": "<Name>.Server.csproj",
      "documentName": "v1",
      "aspNetCoreEnvironment": "NSWAG",
      "noBuild": true
    }
  },
  "codeGenerators": {
    "openApiToTypeScriptClient": {
      "className": "{controller}Client",
      "moduleName": "<Name>",
      "template": "Fetch",
      "typeScriptVersion": 5.0,
      "operationGenerationMode": "MultipleClientsFromOperationId",
      "typeStyle": "Interface",
      "dateTimeType": "Date",
      "markOptionalProperties": true,
      "output": "../<name>.client/src/clients/<Name>.ts"
    }
  }
}
```

Commit the generated client. CI doesn't regenerate it.

### 7. Client

```bash
cd <name>.client
npm i react@latest react-dom@latest react-router@latest @radix-ui/themes@latest classnames recharts@latest
npm i -D vite@latest @vitejs/plugin-react@latest typescript@~6.0 tailwindcss@latest @tailwindcss/postcss@latest postcss \
  eslint@latest @eslint/js globals typescript-eslint@latest eslint-plugin-react-hooks@latest eslint-plugin-react-refresh@latest \
  @types/react@latest @types/react-dom@latest @types/node@26
```

Set `"engines": { "node": ">=22.22" }` in package.json. Set the scripts to `"dev": "vite"`, `"build": "tsc -b && vite build"`, and `"lint": "eslint . --report-unused-disable-directives"`.

`vite.config.ts`, with dev HTTPS and the `/api` proxy:

```ts
import { fileURLToPath, URL } from "node:url";
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import fs from "node:fs";
import child_process from "node:child_process";

const certFile = "<name>.client.pem";
const keyFile = "<name>.client.key";
if (!fs.existsSync(certFile) || !fs.existsSync(keyFile)) {
  const r = child_process.spawnSync("dotnet",
    ["dev-certs", "https", "--export-path", certFile, "--format", "Pem", "--no-password"],
    { stdio: "inherit" });
  if (r.status !== 0) throw new Error("Could not create dev certificate.");
}

const target = "http://localhost:5059";

export default defineConfig({
  plugins: [react()],
  resolve: { alias: { "@": fileURLToPath(new URL("./src", import.meta.url)) } },
  server: {
    port: 5173,
    strictPort: true,
    proxy: { "^/api": { target, secure: false } },
    https: { key: fs.readFileSync(keyFile), cert: fs.readFileSync(certFile) },
  },
});
```

Add `*.pem` and `*.key` to the client's `.gitignore`.

Other client files:
- `postcss.config.js`: `export default { plugins: { "@tailwindcss/postcss": {} } }`
- `src/index.css`: `@import "tailwindcss";`
- `main.tsx`: wrap the app in Radix `<Theme>` and import `@radix-ui/themes/styles.css`. Use declarative routing (`BrowserRouter`, `Routes`, `Route` from `"react-router"`) with a layout route that holds the nav bar.

`eslint.config.js` (flat config):

```js
import js from "@eslint/js";
import globals from "globals";
import tseslint from "typescript-eslint";
import reactHooks from "eslint-plugin-react-hooks";
import { reactRefresh } from "eslint-plugin-react-refresh";
import { defineConfig, globalIgnores } from "eslint/config";

export default defineConfig([
  globalIgnores(["dist", "src/clients"]),
  {
    files: ["**/*.{ts,tsx}"],
    extends: [js.configs.recommended, tseslint.configs.recommended,
              reactHooks.configs.flat.recommended, reactRefresh.configs.vite()],
    languageOptions: { ecmaVersion: 2022, globals: globals.browser },
  },
]);
```

### 8. Local development

`docker-compose.yml` (used locally and on the server):

```yaml
# Postgres for local dev and production. The password comes from .env (not committed).
name: <name>

services:
  postgres:
    image: postgres:19
    container_name: <name>_postgres
    restart: unless-stopped
    # sized for a 1-2 GB instance; drop or raise on bigger machines
    command: ["postgres", "-c", "shared_buffers=256MB", "-c", "max_connections=50"]
    environment:
      POSTGRES_DB: <name>
      POSTGRES_USER: <name>
      POSTGRES_PASSWORD: ${POSTGRES_PASSWORD:?copy .env.example to .env and set a password}
    ports:
      - "127.0.0.1:5432:5432"
    volumes:
      # postgres 18+ images keep data in /var/lib/postgresql/<major>/docker - mount the parent
      - pg_data:/var/lib/postgresql
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U <name> -d <name>"]
      interval: 2s
      timeout: 3s
      retries: 5
      start_period: 30s

# fixed name so the data survives a different folder or project name
volumes:
  pg_data:
    name: <name>_pgdata
```

`.env.example`:

```
# copy to .env; use the same password on both lines and keep the single quotes
POSTGRES_PASSWORD='change-me'
ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=<name>;Username=<name>;Password=change-me'
```

Run it:

```bash
cp .env.example .env            # set a password
docker compose up -d --wait
cd <Name>.Server
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Database=<name>;Username=<name>;Password=..."
dotnet run                      # http://localhost:5059, migrations apply on start
cd ../<name>.client && npm run dev   # https://localhost:5173
```

### 9. Deploy

The pipeline: a manual GitHub Actions run builds a self-contained linux-x64 bundle and sends it over SSH. On the server, systemd runs the app from a `current` symlink. If the health check fails, the deploy rolls back to the previous release.

**`.github/workflows/deploy.yml`**

```yaml
name: Deploy

on:
  workflow_dispatch:

# never run two deploys against the same server at once
concurrency:
  group: deploy-production
  cancel-in-progress: false

permissions:
  contents: read

jobs:
  deploy:
    runs-on: ubuntu-latest
    timeout-minutes: 30
    steps:
      - uses: actions/checkout@v7

      - uses: actions/setup-dotnet@v6
        with:
          dotnet-version: 10.0.x

      - uses: actions/setup-node@v7
        with:
          node-version: 26
          cache: npm
          cache-dependency-path: <name>.client/package-lock.json

      - name: Publish (also builds the client into wwwroot)
        run: >
          dotnet publish <Name>.Server/<Name>.Server.csproj
          -c Release -r linux-x64 --self-contained true -o out/app

      - name: Bundle
        run: |
          mkdir -p out/deploy
          cp deploy/<name>.service docker-compose.yml out/deploy/
          tar -czf release.tgz -C out .

      - name: Setup SSH
        env:
          SSH_KEY: ${{ secrets.DEPLOY_KEY }}
          KNOWN_HOSTS: ${{ secrets.PROD_KNOWN_HOSTS }}
        run: |
          mkdir -p ~/.ssh && chmod 700 ~/.ssh
          printf '%s\n' "$SSH_KEY" > ~/.ssh/id_deploy && chmod 600 ~/.ssh/id_deploy
          printf '%s\n' "$KNOWN_HOSTS" > ~/.ssh/known_hosts

      - name: Upload and deploy
        env:
          HOST: ${{ secrets.DEPLOY_HOST }}
          USER: ${{ secrets.DEPLOY_USER }}
        run: |
          ssh_opts=(-i ~/.ssh/id_deploy -o StrictHostKeyChecking=yes -o BatchMode=yes)
          bundle="/tmp/<name>-${GITHUB_SHA}.tgz"
          scp "${ssh_opts[@]}" release.tgz "$USER@$HOST:$bundle"
          scp "${ssh_opts[@]}" deploy/remote-deploy.sh "$USER@$HOST:/tmp/<name>-deploy.sh"
          ssh "${ssh_opts[@]}" "$USER@$HOST" "sudo bash /tmp/<name>-deploy.sh '$GITHUB_SHA' '$bundle'"

      - name: Remove SSH key
        if: always()
        run: rm -f ~/.ssh/id_deploy
```

The deploy needs these repository secrets: `DEPLOY_HOST`, `DEPLOY_USER`, `DEPLOY_KEY`, and `PROD_KNOWN_HOSTS`. For `PROD_KNOWN_HOSTS`, use `ssh-keyscan -H <host>`, then check it against `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` on the server. App secrets live on the server, not in GitHub.

**`deploy/<name>.service`**

```ini
[Unit]
Description=<Name> website
After=network-online.target docker.service
Wants=network-online.target

[Service]
Type=exec
WorkingDirectory=/opt/<name>/current/app
ExecStart=/opt/<name>/current/app/<Name>.Server
EnvironmentFile=/etc/<name>/<name>.env
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5000
Environment=DOTNET_NOLOGO=1
Environment=HOME=/var/lib/<name>
Restart=always
RestartSec=5
TimeoutStopSec=30
SyslogIdentifier=<name>
# throwaway user, read-only filesystem; the app only logs to the console
DynamicUser=yes
StateDirectory=<name>
NoNewPrivileges=yes
ProtectSystem=strict
ProtectHome=yes
PrivateTmp=yes

[Install]
WantedBy=multi-user.target
```

**`deploy/remote-deploy.sh`** (runs as root on the server)

```bash
#!/usr/bin/env bash
# Unpacks a release next to the previous ones, switches the "current" symlink, restarts the service,
# and switches back if the new release doesn't pass /healthz.
set -euo pipefail

name=<name>
release="$1"   # commit sha
bundle="$2"    # uploaded tarball
app_dir=/opt/$name
releases="$app_dir/releases"
env_file=/etc/$name/$name.env
health_url=http://127.0.0.1:5000/healthz
keep=5

[ -f "$env_file" ] || { echo "missing $env_file - see deploy/README.md" >&2; exit 1; }

target="$releases/$release"
rm -rf "$target"; mkdir -p "$target"
tar -xzf "$bundle" -C "$target"; rm -f "$bundle"
chmod +x "$target/app/"*.Server

# postgres; "up" leaves the container alone when the compose file hasn't changed
mkdir -p "$app_dir/compose"
cp "$target/deploy/docker-compose.yml" "$app_dir/compose/docker-compose.yml"
docker compose -f "$app_dir/compose/docker-compose.yml" --env-file "$env_file" up -d --wait --wait-timeout 300

if ! cmp -s "$target/deploy/$name.service" "/etc/systemd/system/$name.service"; then
    cp "$target/deploy/$name.service" "/etc/systemd/system/$name.service"
    systemctl daemon-reload
    systemctl enable "$name"
fi

previous="$(readlink -f "$app_dir/current" || true)"

switch_to() {
    ln -sfn "$1" "$app_dir/current.tmp"
    mv -Tf "$app_dir/current.tmp" "$app_dir/current"
    systemctl restart "$name"
}

healthy() {
    for _ in $(seq 1 60); do
        curl -fsS -o /dev/null "$health_url" && return 0
        sleep 2
    done
    return 1
}

switch_to "$target"
if healthy; then
    echo "deployed $release"
else
    echo "release $release did not come up:" >&2
    journalctl -u "$name" -n 100 --no-pager >&2 || true
    if [ -n "$previous" ] && [ -d "$previous" ] && [ "$previous" != "$target" ]; then
        echo "rolling back to $previous" >&2
        switch_to "$previous"
        healthy && echo "rollback is up" >&2 || echo "rollback did not come up either" >&2
    fi
    exit 1
fi

# keep the newest $keep releases, never the live one
ls -1dt "$releases"/*/ | tail -n +$((keep + 1)) | while read -r old; do
    [ "$(readlink -f "$old")" = "$(readlink -f "$app_dir/current")" ] || rm -rf "$old"
done
```

**One-time server setup (newest Ubuntu LTS).** Also write these steps into `deploy/README.md`.
1. Add swap on a small instance: `sudo fallocate -l 2G /swapfile && sudo chmod 600 /swapfile && sudo mkswap /swapfile && sudo swapon /swapfile`, then add `/swapfile none swap sw 0 0` to `/etc/fstab`.
2. Install Docker with the compose plugin: `curl -fsSL https://get.docker.com | sudo sh`.
3. Create `/etc/<name>/<name>.env` with mode 600. It holds `POSTGRES_PASSWORD`, `ConnectionStrings__Postgres` (with `Host=localhost`) and any other app secrets.
4. Install Nginx as the reverse proxy:
   ```nginx
   server {
       listen 443 ssl;
       http2 on;
       server_name <domain>;
       ssl_certificate     /etc/ssl/<name>/origin.pem;
       ssl_certificate_key /etc/ssl/<name>/origin.key;
       location / {
           proxy_pass http://127.0.0.1:5000;
           proxy_http_version 1.1;
           proxy_set_header Host $host;
           proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
           proxy_set_header X-Forwarded-Proto $scheme;
           proxy_set_header Connection "";
       }
   }
   ```
5. Set up Cloudflare:
   - Proxied DNS record, SSL mode **Full (strict)**.
   - The simplest origin certificate is a Cloudflare Origin CA cert, which is long-lived and needs no renewal cron. The alternative is an ACME certificate (for example from Google Trust Services or Let's Encrypt) renewed by a cron job.
6. Firewall: allow 443 (ideally only from Cloudflare's IP ranges) and SSH for deploys, with key-only auth.
7. Give the deploy user passwordless sudo. The `ubuntu` user on Lightsail/EC2 images already has it.
8. Back up Postgres daily, keeping 14 days of dumps:
   ```
   0 4 * * * root docker exec <name>_postgres pg_dump -U <name> -d <name> -Fc > /var/backups/<name>/pg-$(date +\%F).dump && find /var/backups/<name> -name 'pg-*.dump' -mtime +14 -delete
   ```
   Put that line in `/etc/cron.d/<name>-backup`, after `mkdir -p /var/backups/<name>`.
   - Also turn on Lightsail automatic snapshots, because the dumps sit on the same disk as the database.
   - To restore: `docker exec -i <name>_postgres pg_restore -U <name> -d <name> --clean --if-exists < file.dump`.
   - Warning: `docker compose down -v` or `docker volume prune` deletes the data.

### 10. Verify before calling it done

- `dotnet build` passes and regenerates `src/clients/<Name>.ts`.
- In the client, `npm run lint` and `npm run build` pass.
- `docker compose up -d --wait` comes up healthy. `dotnet run` applies migrations, and `\dt` in `psql` shows `items` and `__EFMigrationsHistory`.
- `curl http://localhost:5059/healthz` returns 200. The Vite dev site loads and `/api/Item/GetRecent` goes through the proxy.
- `dotnet publish -c Release -r linux-x64 --self-contained -o out/app` produces `out/app/wwwroot/index.html`.
- After the first deploy, the workflow log shows `deployed <sha>` and `systemctl status <name>` is active. Then browse to `https://<domain>`.
