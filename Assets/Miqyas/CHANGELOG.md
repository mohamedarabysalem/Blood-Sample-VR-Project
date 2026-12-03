# Changelog

## 0.1.2 — 2026-10-13
Aligned with the experience-key backend answers (dev, 2026-10-13):
- `VerifyTrainee` now handles **403** (trainee's org not/no-longer granted the experiment →
  un-grant / cut subscription) with a clear message, distinct from 404 (unknown code).
- xAPI default `flushIntervalSeconds` 10s → **20s**. The xAPI rate limit is **per organization**
  (120 req/min), shared by all that org's headsets; 15-30s keeps headroom. Scores (`/attempts`)
  remain unlimited, so they always get through even if xAPI is throttled.
- Supports experience-level keys (`miq_exp_…`) with no code change (same Bearer usage); org-level
  `miq_xapi_…` keys still work for single-org builds.

## 0.1.1 — 2026-10-12
- Live session verified end-to-end against production (open session → join → verify returns
  live_session → real statements counted on the dashboard).
- **Fix:** `MiqyasLiveSession.station_key` → `station` to match the live response (the contract
  draft said `station_key`; the server sends `station`). Removed unused `opened_at`.

## 0.1.0 — 2026-10-12
First package. Built to Miqyas Contract 1.0 (verified live 2026-10-07 / 2026-10-11).
- `MiqyasClient`: verify trainee (with optional `experiment` → `live_session`), start/finish
  attempt, headset-side score validation, offline store-and-forward for attempts.
- `MiqyasXapi`: statement builders for all 6 verbs, batching, flush timer, retry/back-off,
  `429` handling, per-statement result handling (match by `statementId`), test-event mode.
- Example, README, assembly definition (`AlAmad.Miqyas`).

Known limitations:
- Not yet compile-tested inside the Unity editor.
- Live xAPI needs the server verify-extension (`live_session`), pending Al-Amad approval; until
  then xAPI runs in test-event mode (configure `testProgramId` / `testEnrollmentId`).
