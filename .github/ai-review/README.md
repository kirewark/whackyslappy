# AI release gate

`release.yml` runs once a night (08:37 UTC, which is 2:37 am in Chicago in winter and 3:37 am in summer). It can also be started by hand from the Actions tab with **Run workflow**. Each run takes the newest green `ci` build of `main` and makes one of three decisions:

| Verdict | What happens |
|---|---|
| **approve** | Tag, provenance attestation and GitHub Release. VM 112 deploys it within 5 minutes. No person is involved. To pause, set the repository variable `HOLD_RELEASES` to `true`: every release then waits in `production-manual`. |
| **fix** | An `ai-review` issue for the agents. No release. |
| **escalate** | A `needs-erik` issue. The release waits in `production-manual`. Hermes tells the owner (Discord) and approves or rejects it on the owner's word. |

## Files

| File | Role |
|---|---|
| `collect.sh` | Gathers the evidence: the diff since the last release, the commit list, a gitleaks scan, the browser smoke test and screenshots. It also packs the exact build that ships. |
| `review.py` | Runs the scripted prechecks, then asks the models in order and writes the verdict. |
| `models.toml` | Which models review a release, in what order, and with which settings. |
| `prompt.md` | The instructions every model gets. |

## The chain of models

`chain` in `models.toml` lists the models to ask, in order:

- The first model gives a verdict.
- Only an **escalate** goes on to the next model, and the last answer stands.
- With one entry, there is no second opinion.

Today's chain is `["sonnet", "opus"]`. Claude Sonnet 5.5 reviews. Claude Opus 5.5 is asked only when Sonnet escalates, and Opus can still approve, request a fix or escalate to the owner.

The scripted prechecks run first and cost nothing. These are secrets, changes under `.github/`, a broken boot, an oversized diff and breaking changes. When a precheck stops a release, no model is asked.

A night costs nothing in three cases:

- No new green build.
- Nothing under `Whackyslappy/` changed since the last release.
- Nothing under `Whackyslappy/` changed since the last commit the gate reviewed. This covers a fix request nobody has acted on yet.

The gate marks every commit it decides on with an `ai-release-gate` commit status. It only trusts its own statuses, so a fake one cannot skip a review.

## Swapping models

**Use a model that is already defined.** Edit `chain`, for example `chain = ["sonnet"]` to drop the second opinion. This commit touches `.github/`, so the next review escalates to the owner. That's expected.

**Try a different order without a commit.** Set the repository variable `AI_REVIEW_CHAIN` under Settings > Secrets and variables > Actions > Variables, for example `haiku,sonnet`. It replaces `chain` on every run until you delete it. It can only name entries already in `models.toml`, so a typo fails the run with a clear message. To see the effect at once, start **Run workflow** with **again** ticked; that re-reviews a build that was already reviewed.

**Add a new model.** Add a `[models.<name>]` table, then put the name in `chain`:

```toml
[models.sonnet6]
model = "claude-sonnet-6"        # the API model id
label = "Claude Sonnet 6"        # shown in the release notes and the commit status
price_in = 2.00                  # USD per million tokens, for the cost line only
price_out = 10.00
```

Before relying on a new model:

1. Check that it supports structured output (`output_config.format` with a JSON schema) and the `effort` setting. It also needs `server-side-fallback-2026-07-01`, or set `server_fallback = false`.
2. Run it once with **again** ticked. Read its verdict and the cost line in the run summary.
3. If it needs different instructions, copy `prompt.md` to a new file in this folder and set `prompt = "<file>.md"` on that entry.

## Settings

Each entry starts from `[defaults]` and can override any of these:

| Key | Meaning | Today |
|---|---|---|
| `provider` | Which API to call. Only `anthropic` is implemented. | `anthropic` |
| `model` | API model id | |
| `label` | Display name, one line, at most 40 characters | |
| `effort` | `low` / `medium` / `high` / `xhigh` / `max`. Higher effort means more thinking, which is billed as output tokens. | `high` (Haiku: `medium`) |
| `max_tokens` | Output cap, thinking included (1024–128000) | `16000` |
| `server_fallback` | If the model declines, Anthropic retries on its default fallback model. Haiku 5.5 has no fallback. | `true` (Haiku: `false`) |
| `max_images` | Screenshots sent with the diff, about 1.5K input tokens each (0–10) | `4` |
| `prompt` | Instructions file in this folder | `prompt.md` |
| `price_in`, `price_out` | USD per million tokens. They only feed the cost estimate. | |
| `long_prompt_tokens`, `price_in_long`, `price_out_long` | Prices for prompts above that size (Haiku 5.5: above 100K tokens) | |

`review.py` checks every entry, not only the ones in the chain. A typo in a key name, an unknown provider or an out-of-range value fails the run before any model is called, with no release and no issue.

## Cost

The run summary and `verdict.json` show each model's token counts and an estimated cost at the prices in `models.toml`. The real bill is in the Anthropic Console, where this key should sit in its own workspace with a monthly spend limit.

Measured on November 2026 traffic, a night's batch of pushes is about 50K input and 5K output tokens:

| Model | One night's review | A month of nightly reviews |
|---|---|---|
| Claude Sonnet 5.5 | about $0.15 | about $4–5 |
| Claude Opus 5.5 (only on escalation) | about $0.30 | rare |
| Claude Haiku 5.5 | about $0.01 | under $1 |

The largest diff a model ever sees is 600K characters, about 190K tokens; bigger diffs go to the owner unread. That caps one Sonnet review near $0.45.

## Another provider

`review.py` sends each entry to `PROVIDERS[provider]`. To add one:

1. Write a function with the signature of `ask_anthropic`: same arguments, and it returns `(verdict, record)` or raises `InfraError`.
2. Add it to `PROVIDERS`.
3. Put its API key in the `ai-review` environment and pass it to the **Verdict** step in `release.yml`.

The verdict must pass `validate()`, like any other model's.

## Who can change this

Everything in this folder is under `.github/`, so any change escalates the next release to the owner. That scripted check is the only guard: the agents push to this repository with the owner's account, so GitHub itself cannot stop them editing these files, and `AI_REVIEW_CHAIN` can be set the same way. It can only pick entries defined here, so remove a spare entry if you would not trust it to approve a release on its own.

Scheduled workflows stop after 60 days without activity in the repository, and GitHub can delay scheduled runs by several minutes or more when it is busy.
