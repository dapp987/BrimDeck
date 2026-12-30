# BrimDeck Enhanced workflow

Use the existing project chats. Keep IDs, machine paths, decisions in progress and evidence in the main checkout under `.scratch/<feature>/`. Never commit these records. Park chats that have no active ticket.

| Chat | Responsibility |
| --- | --- |
| 00 Communication | User decisions, scope, approvals, backups, publication and activation |
| 01 Orchestrator | Dependencies, worktrees, integration, review and package verification |
| 02 Aeri & Media | Windows sessions, Aeri matching and lyrics |
| 03 Browser Extension & Native Host | Captions, browser registration and native messaging |
| 04 Performance Benchmark | Baselines, reproducible measurements and comparison |
| 05 CPU & Background | Polling, idle work and process lifetime |
| 06 Memory & Cache | Retention, allocations and cache limits |
| 07 Rendering & GPU | Rendering cost and frame pacing |
| 08 Upstream Sync & Release | Staged owner updates and release tooling |
| 09 QA & Regression | Test harnesses, required checks and portable package validation |

## From a request to a local package

1. Chat 00 records intent and accepted test boundaries in `spec.md`. Chat 01 creates numbered tickets as described in [issue tracker](issue-tracker.md), recording dependencies, owner, base SHA and completion criteria. Ask product questions in 00.
2. Start each ready ticket in its own worktree and branch from `fork/integration`. Give the executor the main checkout’s local ticket path and exclusive file ownership. Preserve `main`, the historical `fork/lyrics` branch and concurrent edits.
3. Test a failing example before each fix. For performance work, 04 first captures a reproducible baseline. Compare the same workload, duration and build configuration after the change. Report synthetic counts separately from measured CPU, memory or frame times.
4. Executors commit only their files, merge the current integration tip, rerun affected tests and append evidence, limitations and SHA under the ticket’s Comments heading. Chat 01 reviews Standards, Spec and Bugs against the ticket base, merges reviewed commits and verifies the assembled fork. Remove only clean, merged worktrees.
5. For each enduring tweak, add an executable regression test and register its required pass evidence in `scripts/enhanced/Test-Enhanced.ps1`. Include any new runtime files in the packaging checks. A missing test must fail verification even when the rest of the suite passes.
6. Follow [Enhanced maintenance](../enhanced.md) for owner updates, package creation and recovery. Record the tested commit, ZIP hash, results and remaining live checks locally. Chat 00 handles approved publication and activation.
