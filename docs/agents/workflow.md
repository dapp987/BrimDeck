# BrimDeck fork workflow

- 00 Communication owns user decisions and status. Record agreed scope and test boundaries in the local spec. Relay changes to 01 and read its reports. Keep user questions in 00.
- 01 Orchestrator owns the dependency graph, integration branch, merges and verification. Follow the implement-spec flow with visible executor chats. Assign one owner per ticket. Track branch, worktree, dependencies, evidence and blockers under the main checkout’s .scratch/<feature>/issues/. Keep chat IDs local.
- Executors use the shared spec and their assigned ticket. Work on a dedicated branch in an isolated worktree, test first at the agreed boundaries, commit only owned changes and report the commit, test results and limitations. Preserve concurrent edits.
- Before integration, check the ticket base and merge the latest integration tip into dependent work. Review against upstream/main for Standards, Spec and Bugs. Run the app build and full test executable after merging. Distinguish synthetic evidence from live verification.
- For an upstream update, start with a clean checkout. Run git fetch upstream --no-tags, git switch fork/lyrics and git merge upstream/main. Resolve overlapping lyrics edits preserving both intents, then repeat verification. Keep main clean. Rebuild the fork after each update. Do not publish changes without user approval.
