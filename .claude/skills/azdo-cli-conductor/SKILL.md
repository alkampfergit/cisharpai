---
name: azdo-cli-conductor
description: Drive a single Cisharpai GitHub work item through the automated issue agent. Use when asked to dispatch, follow, steer or review a specific issue through its pull request. For planning use epic-planner. For a whole epic use epic-orchestrator.
---

# Conduct one Cisharpai work item

Adapted from [azdo-cli-conductor at 26f618a](https://github.com/alkampfergit/azdo-cli/blob/26f618a27ddf02b1d4a14441c6872738a66af63b/.agents/skills/azdo-cli-conductor/SKILL.md). The [unaltered snapshot](references/upstream.md) documents the source. Its repository, npm preview, global install and release commands belong to azdo-cli. Use the Cisharpai procedure below in this checkout.

## 1. Identify the work item and authority

- Read the local `AGENTS.md`, `.automata/config.json` and the target issue. Verify the selected repo against `git remote get-url origin` and check the GitHub identity. Scope every operation explicitly to `alkampfergit/cisharpai`. Stop on a repository mismatch.
- Distinguish a status check, backlog creation and an instruction to drive implementation. Only perform actions the user authorized. Checking status or importing the skill never starts an agent. Never post comments, dispatch work, request reviews, merge or publish outside that scope.
- Reuse the requested issue. If asked to create a new item, search for duplicates first. Include the use case, decisions, dependencies, file ownership, testable criteria and exclusions. For a new epic use the repository's `🎯 EPIC — ` title convention.
- Check for an existing PR, prior replies and pending work before taking action. Check native blockers and the parent epic. Confirm prerequisite PRs actually landed on the intended base. Manual closure can remove a blocker without implementing the prerequisite.

Read-only examples for a shell where `issue` holds the exact issue number:

```sh
repo=alkampfergit/cisharpai
gh api user --jq .login
gh issue view "$issue" -R "$repo" --json number,title,body,state,labels,comments
gh api "repos/$repo/issues/$issue/dependencies/blocked_by" --paginate --jq '.[] | [.number,.state,.title]'
gh pr list -R "$repo" --base develop --state open --json number,title,body,closingIssuesReferences
```

## 2. Dispatch one ready child

The repository uses the `automated` label for discovery. Apply it only to the authorized child, once. Leave the tracking epic and siblings alone. If already running, resume monitoring. Labels and blocked-by relationships are independent.

Check `.automata/do-work-issue-discuss.md` before steering. The bot expects a new explicit implementation request to move from discussion to coding. When authorized to direct the work, send one clear request on the issue and check that it has been received. Include agreed decisions, scope and the following delivery details.

- Create one feature branch from the current `develop` for this child. Open one PR back to `develop` with `Closes #<child-number>` and link to it from the issue. Mention the parent without a closing keyword.
- Follow the repository's Spec Kit and `AGENTS.md` requirements. Include focused NUnit tests and documentation. Verify .NET 8 and 10 using `pwsh -NoProfile -File scripts/build.ps1`. The current bot prompt templates include npm commands from another project. Explicitly specify these .NET checks for Cisharpai.
- Report the test commands and results. Address CI, SonarCloud and review findings. Do not have the bot merge, push to the base branch, or publish a package.

## 3. Monitor replies and the PR

- Match the exact issue number using closing references and the PR link. Do not match #12 to #124. Check the actual head SHA and base before review.
- The agent can edit a single `automata do-work: working…` comment into a plan, question or PR link. Compare comment IDs, update times and body hashes across checks. Check both issue and PR conversations. A working notification alone is progress.
- For a single check, report the current state and next dependency. When asked to monitor, poll about every 30 seconds while active, back off for rate limits, and recheck after each change. Avoid duplicate replies or simultaneous watchers for one item.
- Answer authorized questions in one numbered reply. Use the issue and repository decisions, keep unrelated work out of scope, and escalate genuine product decisions. Record what was agreed.

## 4. Review the current revision

When authorized to conduct a PR review, use this loop. This section takes precedence over the epic checklist's single-tick waiting instructions.

1. Check review history and pending requests for the exact PR. Request GitHub Copilot's adaptive code review for the current head using the repository procedure. Count accepted requests, including pending rounds, toward a maximum of three per PR.
2. Wait for Copilot to submit that review. Poll about every 30 seconds. A pending review is an active wait, including when CI or SonarCloud has already flagged findings. Avoid duplicate requests.
3. Read the full review body and inline threads. Check CI and SonarCloud on that head, including new issues, hotspots and coverage. Send the implementing agent one actionable list with tests or verification needed. Verify the fixes on its next head.
4. If Copilot found actionable issues, request the next round after the fixes are pushed and wait again. Stop requesting reviews when Copilot has no actionable findings or three requests have been made. Wait for the third review to finish, address its findings and verify the final head without requesting a fourth review. Continue resolving CI and SonarCloud findings even if Copilot is clean.

Use the [repository PR checklist](../epic-orchestrator/references/pr-checklist.md) for quality checks and repository-specific review commands.

For SDK consumer checks, test locally packed NuGet packages in an isolated app. Check the actual workflow inputs before any separate dispatch. Live integration tests can cost money. A push to `develop` can publish NuGet packages.

## 5. Finish

Report issue and PR links, head revision, test evidence, review rounds, SonarCloud status, unresolved risks and the next required action. Leave merging to the maintainer unless explicitly authorized. Merge one PR at a time. After a merge, verify the child closed, confirm its changes are on `develop`, and report newly unblocked items. Do not dispatch another child automatically.
