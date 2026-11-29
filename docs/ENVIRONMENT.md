# Environment audit

Audited on 2026-11-02 in `C:\Users\Douglas\Documents\lifeverse`.

| Item | Observed result | Status |
|---|---|---|
| OS | Microsoft Windows 10.0.26300.9818, x64 | Available |
| PowerShell | 7.6.5 | Available |
| Godot executable | Not installed system-wide; official portable Godot 4.7.2 .NET downloaded to ignored `.tools` for verification | Available locally to this checkout |
| Existing Godot metadata | Root placeholder declares Godot 4.7, non-.NET, Compatibility renderer | Migrated into dedicated projects |
| Project pin | Godot 4.7.2 stable .NET; `Godot.NET.Sdk/4.7.2` | Package restore/build pending final verification |
| .NET SDK | 10.0.301 x64; 10.0.102 also installed | Available |
| .NET runtime | Microsoft.NETCore.App and Microsoft.AspNetCore.App 10.0.9 | Available |
| Docker / Compose | `docker` executable not found | Blocked |
| Git | 2.53.0.windows.1 | Available; directory was not a repository at audit time |
| PostgreSQL tools | `psql`/`pg_isready` 18.3 | Available |
| Local PostgreSQL | `localhost:5432 - no response` | Server not running |
| Isolated PostgreSQL QA | PostgreSQL 18 cluster in ignored `.tools`, port 55432; stopped after tests | Migrations and persistence verified |
| EF migrations | Local tool manifest pins dotnet-ef 10.0.9 | Available |

## Port snapshot

TCP ports 5000, 5001, 5432, 6379, 7070, 7777, 8080, 9000, and 9001 were not listening at audit time. This is a point-in-time observation, not a reservation. The development defaults use 8080 (API), 7070 (island health), and 7777/UDP (future ENet).

## Consequences

The API and Godot C# assemblies compile with the installed .NET SDK. Client, creator, and world scenes were launched with the verified portable engine. Docker startup, PostgreSQL integration, migration application, and container persistence/restart checks still require Docker Desktop or another compatible Docker engine.

## Phase 03 verification note

The shared protocol, API, client assembly, and island-server assembly compile cleanly after the multiplayer changes. `dotnet test` builds the test assembly, but the installed VSTest 18.6 runner loses its testhost after discovery on this Windows sandbox (including a filter containing only the deterministic protocol tests); this is retained as an environment limitation rather than reported as a passing runtime suite.


## Cadastro e login abertos (de qualquer lugar)

Não há bloqueio por país, convite ou lista de permissão: qualquer pessoa pode se cadastrar (`POST /api/v1/auth/register`) e entrar (`POST /api/v1/auth/login`) de qualquer lugar. O que existe é um limite por endereço IP, para frear tentativa de adivinhar senha:

- `RateLimits:AuthPerMinute` (padrão **30** por minuto por IP): cadastro e login. Quem divide um IP (casa, escola, operadora móvel) tem folga; ao passar, a API responde 429 e o jogo pede para esperar um minuto.
- `RateLimits:RefreshPerMinute` (padrão **120** por minuto por IP): renovação da sessão e saída. O jogo renova o login sozinho cerca de a cada 14 minutos.
- `Network:ForwardedHeaders` (padrão desligado): se a API fica atrás de um proxy reverso (Nginx, Caddy, Traefik, Cloudflare), todos os jogadores apareceriam com o IP do proxy e dividiriam o mesmo limite. Com `true` a API usa o IP do cabeçalho `X-Forwarded-For`. **Só ligue se a API só puder ser alcançada pelo proxy** e ele mesmo escrever esse cabeçalho; senão qualquer um poderia forjá-lo e fugir do limite.

Variáveis de ambiente usam `__`: por exemplo `RateLimits__AuthPerMinute=60` e `Network__ForwardedHeaders=true`.

## Painel (serviço separado)

Ver [PANEL.md](PANEL.md).

- Na API: `Panel:Origins` (endereços do painel que o navegador pode usar para chamar a API, separados por vírgula; vazio recusa todos) e `Panel:Url` (opcional; redireciona os antigos `/admin` e `/admin/economia`).
- No serviço do painel: `API_URL` (endereço público da API).
