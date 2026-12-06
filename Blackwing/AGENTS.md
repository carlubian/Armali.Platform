# Agent Operating Guide

Blackwing is a private, multi-user image catalog: upload, tag (People, Places,
Topics), browse, and download images. It lives beside Segaris in the Armali
Platform repository and reuses its stack and conventions, but is an independent
application.

## Startup Routine

1. Read this file and `README.md`.
2. Read `docs/ROADMAP.md` to find the current phase and resolved decisions.
3. Read the relevant sections of `docs/REQUIREMENTS.md` and
   `docs/ARCHITECTURE.md` for the task.
4. Inspect the code and tests related to the task. When a convention is
   unclear, look at how Segaris (`../Segaris`) solves it and adapt it.

## Scope Rule

This is the first iteration of Blackwing. Do not consult older commits or
branches mentioning Blackwing: they are discarded prototypes and are not a
source of requirements, design, or code.

## Collaboration Language

The project owner communicates in Spanish. Use Spanish for conversation,
planning, and summaries. Code, identifiers, documentation files, and commit
messages are in English.

## Documentation Rules

- `docs/REQUIREMENTS.md` is the functional source of truth;
  `docs/ARCHITECTURE.md` the technical one; code and tests are the truth for
  implemented behavior.
- Record new, resolved, or deferred decisions in the `docs/ROADMAP.md` decision
  log and update the current phase when a phase completes.
- Operational procedures go under `docs/operations/`.

## Implementation Expectations

- Follow the conventions of the existing code (analyzers, warnings as errors,
  formatting, naming, tests).
- Every image/tag/star query must be scoped to the current user.
- Add tests in proportion to risk; integration tests use Testcontainers
  PostgreSQL.
