# Blackwing

Private, self-hosted image catalog for the Armali Platform: upload images, tag
them by People, Places, and Topics through a processing queue, then browse,
filter, and download them. Each user's collection is fully private.

## Status

Planning complete; implementation starts with Phase 0 (foundation). See
`docs/ROADMAP.md`.

## Documentation

| Document | Purpose |
| --- | --- |
| `docs/REQUIREMENTS.md` | Functional requirements for v1 |
| `docs/ARCHITECTURE.md` | Stack, data model, storage, deployment |
| `docs/ROADMAP.md` | Phases and decision log |
| `AGENTS.md` | Working rules for coding agents |

## Stack

.NET 10 ASP.NET Core + EF Core + PostgreSQL backend, React 19 + TypeScript +
Vite frontend on the Project Armali design system, deployed with Docker Compose
and Caddy. Repository layout and commands will be documented here as Phase 0
lands.
