# Georgie: monthly cost estimate

Prepared 2026-12-08 (America/New_York) for George Kerber. All prices are USD, list price, no tax. **Status: estimate for planning, not a quote.**
Companion to [ARCHITECTURE.md](./ARCHITECTURE.md).

## 1. Bottom line

| Messages per month | Expected total | Worst case with no free grants | Stress case (3x tokens, 3x runtime, Prompt Shields on) |
| ---: | ---: | ---: | ---: |
| 500 | **$0.37** | $0.95 | $1.33 |
| 2,000 | **$1.39** | $3.73 | $5.16 |
| 10,000 | **$6.81** | $18.49 | $36.70 |

- The model is nearly the whole bill. Hosting, geocoding, storage and logs round to cents because the Azure free grants and Static Web Apps Free tier cover this volume.
- Recommended monthly cap: **$10 hard cap, alerts at $2, $5 and $8** (section 7). The expected cost at 10,000 messages is under $7. The stress case at 10,000 messages would exceed $10, which is exactly what the hard stops in section 7 are for: the daily token budget and per-IP limits in ARCHITECTURE.md section 7 trip before the cap does.
- Recommended model: **GPT-6 Luna on Azure OpenAI (Global Standard): $0.10 per 1M input tokens, $0.50 per 1M output tokens, $0.01 per 1M cached input tokens.**

## 2. Assumptions (change these and the math below changes)

One "message" is one visitor question and Georgie's answer.

| Item | Value | Why |
| --- | ---: | --- |
| Static prefix per model call | 3,000 tokens | system prompt ~600, tool schemas ~500, compact site index ~1,900 |
| Variable input, first call | 680 tokens | last 3 turns of history capped at 600, user message capped at 200 chars (~50 tokens), plus overhead |
| Tool round trip | 40% of messages | the rest are answered from the index in the prompt |
| Second call input | first call + 150 (tool call) + 700 (tool result) | tool results are truncated to 700 tokens |
| **Average input per message** | **5,500 tokens** | 3,680 + 0.4 x 4,530 = 5,492, rounded up |
| **Average output per message** | **250 tokens** | 220 final answer, 60 per tool call at 40% |
| Reasoning | none or minimal | reasoning tokens are billed as output, so effort is pinned low (stress case covers it) |
| Wall time per message | 3.0 s | LLM latency plus tool calls; memory billed = 0.5 GB (the 512 MB instance in `functionAppCsharp.bicep`) |
| Share of messages that call the geocoder | 25% | most visitors ask navigation questions |
| Log volume | 1.5 KB per message | metadata only, no message text (ARCHITECTURE.md section 7) |

Messages per visitor session are usually 2 to 4, so 500, 2,000 and 10,000 messages are roughly 150 to 3,500 sessions a month. A village of this size should be near the low end.

## 3. LLM comparison (prices fetched 2026-12-08)

Per-message cost = ((5,500 x input price) + (250 x output price)) / 1,000,000, with no caching. Columns are per 1M tokens.

| Model | Input | Output | Cached input | Per message | Per 1,000 msgs | Per 10,000 msgs | Source |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| GPT-6 Luna (OpenAI direct) | $0.100 | $0.500 | $0.010 | $0.00068 | $0.68 | $6.75 | [1] |
| GPT-6 Luna (Azure OpenAI, Global Standard) | $0.100 | $0.500 | $0.010 | $0.00068 | $0.68 | $6.75 | [2] |
| GPT-5-nano (OpenAI) | $0.050 | $0.400 | $0.005 | $0.00038 | $0.38 | $3.75 | [1] |
| GPT-5.4-nano (OpenAI) | $0.200 | $1.250 | $0.020 | $0.00141 | $1.41 | $14.12 | [1] |
| GPT-4o-mini (OpenAI) | $0.150 | $0.600 | $0.075 | $0.00097 | $0.97 | $9.75 | [1] |
| GPT-4.1-mini (OpenAI) | $0.400 | $1.600 | $0.100 | $0.00260 | $2.60 | $26.00 | [1] |
| Gemini 2.5 Flash-Lite | $0.100 | $0.400 | $0.010 | $0.00065 | $0.65 | $6.50 | [3] |
| Gemini 3.1 Flash-Lite | $0.250 | $1.500 | $0.025 | $0.00175 | $1.75 | $17.50 | [3] |
| Gemini 3.5 Flash-Lite | $0.300 | $2.500 | $0.030 | $0.00228 | $2.27 | $22.75 | [3] |
| Claude Haiku 5.5 (prompts <=100k) | $0.100 | $0.500 | $0.010 | $0.00068 | $0.68 | $6.75 | [4] |
| Claude Haiku 4.5 | $1.000 | $5.000 | $0.100 | $0.00675 | $6.75 | $67.50 | [4] |
| Grok 4.3 (cheapest text model listed) | $1.250 | $2.500 | $0.200 | $0.00750 | $7.50 | $75.00 | [5] |
| gpt-oss-20B on Groq | $0.170 | $0.360 | n/a | $0.00103 | $1.03 | $10.25 | [6] |
| gpt-oss-120B on Groq | $0.330 | $0.710 | n/a | $0.00199 | $1.99 | $19.93 | [6] |
| gpt-oss-120B on Together | $0.150 | $0.600 | n/a | $0.00097 | $0.97 | $9.75 | [7] |
| Qwen3.5 9B on Together | $0.170 | $0.250 | n/a | $0.00100 | $1.00 | $9.98 | [7] |
| GLM-5.3-Flash on Together | $0.150 | $0.500 | $0.030 | $0.00095 | $0.95 | $9.50 | [7] |

Notes:
- **GPT-4.1-nano is not on OpenAI's pricing page today**, and no Llama or Mistral small model is listed at Groq (Llama 3.1 8B is "Contact Sales") or at Together on the pages fetched. The nearest cheap open-weight options are gpt-oss-20B/120B and Qwen/GLM Flash models, shown above.
- xAI's models page lists no "mini" model today. The cheapest text model, Grok 4.3 at $1.25 / $2.50, is about 12x the cost of the others per input token.
- Google's **free tier** exists but marks content as "used to improve our products"; do not use it for a public chat. Paid tier does not.
- Anthropic's Haiku 5.5 input price rises 5x ($0.50 / $2.50) for prompts above 100k tokens; irrelevant here (prompts are ~5k).
- The Azure OpenAI page on azure.microsoft.com renders prices with JavaScript, so Azure prices below come from Microsoft's public Retail Prices API [2].
- Differences between the cheapest few models are **fractions of a cent per 100 messages**. Pick on injection robustness, tool-calling reliability and operations, not on price. Run the red-team suite (ARCHITECTURE.md section 8) on GPT-6 Luna, Claude Haiku 5.5 and Gemini 2.5 Flash-Lite before locking in.

### Recommendation

**GPT-6 Luna via Azure OpenAI, Global Standard deployment.** $0.10 / $0.50 / $0.01 per 1M tokens (input / output / cached input), the same as OpenAI direct [1][2] and tied for cheapest among current-generation small models.
Reasons:
1. Newest-generation small model at the price floor; GPT-5-nano is $0.05 cheaper per 1M input but is older and a reasoning model, and the saving is under a cent at 500 messages.
2. Runs inside George's Azure subscription: **Entra managed identity, no API key to leak**, one invoice, native budget alerts, and a deployment capacity (tokens-per-minute) setting that is a real hard throttle.
3. Data Zone Standard is $0.11 / $0.55 if George wants US-only processing (+10%).

Risks: Azure OpenAI access and regional quota must be approved for the subscription (open question). Fallback: OpenAI direct (same price, but needs an API key in Key Vault) or Claude Haiku 5.5 (same price).

## 4. Monthly cost at 500, 2,000 and 10,000 messages

### 4.1 LLM (GPT-6 Luna, Azure OpenAI)

Per message: (5,500 x $0.10 + 250 x $0.50) / 1,000,000 = $0.001 + $0.000 = **$0.00068**.

| Volume | Math | No caching (headline) | With prefix caching (50% of static prefix hits at $0.01) | 3x stress |
| ---: | --- | ---: | ---: | ---: |
| 500 | 500 x $0.00068 | $0.34 | $0.24 | $1.01 |
| 2,000 | 2,000 x $0.00068 | $1.35 | $0.97 | $4.05 |
| 10,000 | 10,000 x $0.00068 | $6.75 | $4.86 | $20.25 |

Caching math: 50% of the 4,200 static-prefix tokens per message (2,100) billed at $0.01 instead of $0.10 gives $0.00049 per message. At low traffic the cache will often be cold, so the headline ignores it.

### 4.2 Azure Functions (Flex Consumption, the plan `func-village-prod` already uses)

Retail rates, eastus2 [8]: On Demand execution time **$0.000026 per GB-s**, executions **$0.40 per million** (listed as $0.000004 per 10), with a free grant of **100,000 GB-s and 250,000 executions per month per subscription** [9].

| Volume | GB-s (0.5 GB x 3 s x msgs) | Gross: GB-s x $0.000026 + execs x $0.40/M | After free grant |
| ---: | ---: | ---: | ---: |
| 500 | 750 | $0.020 | $0.00 |
| 2,000 | 3,000 | $0.079 | $0.00 |
| 10,000 | 15,000 | $0.394 | $0.00 |

The free grant is shared by every function app in the subscription (the village API, Find Santa, water). 15,000 GB-s is 15% of it, so keep an eye on the total in Cost Management. A separate `func-georgie-prod` app on the same plan type costs $0 when idle (Flex has no always-ready baseline unless configured).
The classic Consumption plan is $0.000016 per GB-s and $0.20 per million executions with a 400,000 GB-s grant [8][9]; no reason to switch.

### 4.3 Azure Static Web Apps

The repo's `staticWebApp.bicep` deploys **Free** (SKU `Free`). Free includes 100 GB bandwidth, free SSL, 2 custom domains per app [10]. The chat widget adds roughly 30 to 60 KB of gzipped JavaScript, so 10,000 sessions is well under 1 GB. **$0.**
Standard is **$9 per app per month** [8] and adds an SLA, custom auth and 5 custom domains. Not needed for Georgie. Upgrading only for Georgie would multiply the bill, so don't.
Chat calls go from the browser straight to the Functions host, as every other API call on the site does (`api.js`), so SWA never proxies them.

### 4.4 Index storage and counters

- Site index plus minutes index snapshot: assume 10 MB in a private Blob container (12 meetings a year, 10 years, ~60 KB of transcript each is ~7 MB). Hot LRS is about $0.0184 per GB-month [8]: 0.01 GB x $0.0184 = $0.0002. With a few thousand blob reads, **about $0.01**.
- Rate-limit and daily-budget counters: reuse the Cosmos serverless account the site already has (the same pattern as the Find Santa counters). About 2 operations per message. I could not resolve a Cosmos serverless meter in the Retail Prices API this session, so this line is an **unsourced allowance of $0.02 to $0.05**. At 10,000 messages that is about 20,000 small operations.
- Search library: MiniSearch or Lunr BM25 in memory. No Azure AI Search ($0 versus a paid tier). SQLite FTS5 is the fallback if the minutes corpus outgrows RAM; it needs no service either.

### 4.5 Geocoding

Share of messages that geocode: 25%. Coordinates typed as decimal degrees or degrees-minutes-seconds need **no geocoder at all** (parsed in code).

| Option | Price | Limits and fit | Monthly at 125 / 500 / 2,500 lookups |
| --- | --- | --- | --- |
| **US Census Geocoder** [11] | **Free**, no key | No SLA. **Tested 2026-12-08: it returned no match for "1 School St, Saint Louisville, OH" and matched "100 N High St, Saint Louisville, OH 43071" to Louisville, Ohio 44641, about 75 miles away.** Needs a "matched city must equal Saint Louisville" guard and cannot be the only source. | $0 |
| **Azure Maps Gen2 (Location Insights Search)** [8][12] | 5,000 free per month, then **$4.50 per 1,000** (Gen1 S1 search was $5.00 per 1,000) | Entra/managed identity auth, SLA, same invoice. | $0 / $0 / $0 (all within 5,000 free) |
| OSM Nominatim public API [13] | Free | **1 request per second maximum, valid User-Agent, attribution, cache results, no autocomplete**, may be withdrawn without notice, discouraged for production apps. Fine for development, not as the production path. | $0 |

Overage math if volume grew: lookups above 5,000 x $4.50 / 1,000. At 20,000 lookups a month: (20,000 - 5,000) x $0.0045 = $67.50 (not expected).
**Recommendation:** Census first (free), then Azure Maps on no-match or locality-mismatch; coordinates never touch either. Both are server-side only (the browser never sees a geocoder key).

The village-limits polygon is a one-time free download from Census TIGERweb (GEOID 3969652, "St. Louisville village", 92 vertices, 3.9 KB, sample in `data/village-limits.tiger.geojson`). Point-in-polygon runs in code at no cost. Census boundaries are not the legal corporate limits; the final polygon should come from the Licking County auditor GIS or village records (open question).

### 4.6 Logging and monitoring

Application Insights ingestion overage is **$2.30 per GB** [14]. 1.5 KB x 10,000 messages = 15 MB = **$0.03** gross; free monthly allowance applies on top. Do not log message text.

### 4.7 Optional: Azure AI Content Safety / Prompt Shields

Standard text records **$0.375 per 1,000** (free tier available) [15]: 500 / 2,000 / 10,000 messages = $0.19 / $0.75 / $3.75. Recommended in phase 3 as an extra layer; the stress column includes it.

### 4.8 Totals

| Line | 500 msgs | 2,000 msgs | 10,000 msgs |
| --- | ---: | ---: | ---: |
| LLM (Luna, no caching) | $0.34 | $1.35 | $6.75 |
| Azure Functions (after free grant) | $0.00 | $0.00 | $0.00 |
| Static Web Apps Free | $0.00 | $0.00 | $0.00 |
| Storage | $0.01 | $0.01 | $0.01 |
| Counters (Cosmos serverless, unsourced allowance) | $0.02 | $0.03 | $0.05 |
| Geocoding (Census free, Azure Maps free tier) | $0.00 | $0.00 | $0.00 |
| Logs (inside free allowance) | $0.00 | $0.00 | $0.00 |
| **Expected total** | **$0.37** | **$1.39** | **$6.81** |
| Worst case, no free grants (adds Functions $0.394, geocoding at $4.50/1K, logs at $2.30/GB) | $0.95 | $3.73 | $18.49 |
| Stress: 3x tokens, 3x runtime, 3x geocodes, Prompt Shields on | $1.33 | $5.16 | $36.70 |

Not included: the existing domain, Cosmos, storage and Function app costs the village site already pays, and George's time.

## 5. One-time and fixed costs

| Item | Cost |
| --- | --- |
| Azure OpenAI deployment | $0 fixed (pay per token on Standard; do not buy provisioned PTUs) |
| Azure Maps account | $0 fixed |
| Private blob container, new Function app, managed identities | $0 fixed |
| Build time (my estimate) | about 3 to 5 working days for phases 1 to 3 in ARCHITECTURE.md section 9, not a cash cost |

## 6. Cost levers if usage surprises you

1. Lower `max_output_tokens` (400 now) and history cap: halves the LLM line.
2. Smaller site-index digest in the prompt (retrieve top 5 pages instead of embedding the whole index): about -35% input.
3. Per-IP and global daily caps (ARCHITECTURE.md section 7) turn abuse into "Georgie is resting, call the Village Hall" rather than a bill.
4. Switch model: Gemini 2.5 Flash-Lite ($0.10/$0.40) or GPT-5-nano ($0.05/$0.40) cut the LLM line 15% to 45% if the red-team results are equal.

## 7. Budget, alerts and a hard stop

- Create an Azure Cost Management **budget of $10 per month scoped to the resource group (or to a `georgie` tag)** with alerts at 20%, 50% and 80% actual and 100% forecasted. Creating budgets and alerts has no charge per Microsoft documentation (not re-verified this session).
- Budgets only alert, they do not stop spend. The hard stops are in the system itself:
  1. Azure OpenAI deployment capacity set to a low tokens-per-minute value (for example 10K TPM): the provider throttles.
  2. App-level daily token budget (default 1.5M tokens a day: about 260 messages and $0.18 a day, about 8,000 messages a month) stored in the counter; when spent, Georgie answers with a canned "back tomorrow" message.
  3. `GEORGIE_ENABLED=false` app setting kill switch; an action group on the 100% alert can call an Azure Function that flips it.
  4. Flex `maximumInstanceCount` = 2 on the Georgie app.

## 8. Sources (all fetched 2026-12-08 unless noted)

[1] OpenAI API pricing, https://platform.openai.com/docs/pricing (Standard tier; gpt-6-luna $0.10 / $0.50 / $0.01 cached; gpt-5-nano $0.05 / $0.40; gpt-5.4-nano $0.20 / $1.25; gpt-4o-mini $0.15 / $0.60; gpt-4.1-mini $0.40 / $1.60; omni-moderation-latest free)
[2] Microsoft Azure Retail Prices API, https://prices.azure.com/api/retail/prices (service "Foundry Models", product "Azure OpenAI GPT6", meters "6-luna ShortCo Inp/Opt/Cd Inp Std Gl" in eastus2: $0.10 / $0.50 / $0.01 per 1M; "Std DZ" $0.11 / $0.55). Marketing page https://azure.microsoft.com/en-us/pricing/details/cognitive-services/openai-service/ shows "$-" because prices load by script.
[3] Gemini Developer API pricing, https://ai.google.dev/gemini-api/docs/pricing (2.5 Flash-Lite $0.10 / $0.40; 3.1 Flash-Lite $0.25 / $1.50; 3.5 Flash-Lite $0.30 / $2.50; free tier content used to improve products)
[4] Anthropic pricing, https://docs.anthropic.com/en/docs/about-claude/pricing (Haiku 5.5 $0.10 / $0.50 up to 100k prompt tokens, cache hit $0.01; Haiku 4.5 $1 / $5)
[5] xAI models and pricing, https://docs.x.ai/docs/models (grok-4.3 $1.25 / $2.50, cached $0.20; no mini model listed)
[6] Groq models, https://console.groq.com/docs/models (gpt-oss-20b $0.17 / $0.36; gpt-oss-120b $0.33 / $0.71; Llama Prompt Guard 2 22M/86M $0.03 / $0.04; Llama 3.1 8B "Contact Sales"). https://groq.com/pricing showed no price table.
[7] Together AI pricing, https://www.together.ai/pricing (gpt-oss-120B $0.15 / $0.60; Qwen3.5 9B $0.17 / $0.25; GLM-5.3-Flash $0.15 / $0.50)
[8] Azure Retail Prices API, region eastus2: Flex Consumption On Demand $0.000026 per GB-s and $0.000004 per 10 executions; Consumption $0.000016 per GB-s and $0.000002 per 10 executions; Static Web Apps Standard $9.00 per app per month; Azure Maps Location Insights Search $4.50 per 1K; Hot LRS blob $0.0184 per GB-month
[9] Azure Functions pricing, https://azure.microsoft.com/en-us/pricing/details/functions/ (Flex free grant 250,000 executions and 100,000 GB-s; Consumption free grant 1M executions and 400,000 GB-s)
[10] Azure Static Web Apps pricing, https://azure.microsoft.com/en-us/pricing/details/app-service/static/ (Free: 100 GB, 2 custom domains; Standard: SLA, 5 domains)
[11] US Census Bureau Geocoding Services API, https://geocoding.geo.census.gov/geocoder/Geocoding_Services_API.pdf and live endpoint `https://geocoding.geo.census.gov/geocoder/geographies/onelineaddress` (test results above; the web fetch tool got a 403 on the HTML page, curl worked)
[12] Azure Maps pricing, https://azure.microsoft.com/en-us/pricing/details/azure-maps/ (5,000 free Search transactions per month on Gen2)
[13] Nominatim usage policy, https://operations.osmfoundation.org/policies/nominatim/
[14] Azure Retail Prices API, Application Insights "Enterprise Overage Data" $2.30 per GB; Log Analytics Analytics Logs ingestion $2.76 per GB
[15] Azure Retail Prices API, Foundry Tools / Content Safety, Standard Text Records $0.375 per 1K, free tier available
[16] Census TIGERweb, https://tigerweb.geo.census.gov/arcgis/rest/services/TIGERweb/Places_CouSub_ConCity_SubMCD/MapServer/4 (St. Louisville village, GEOID 3969652, centroid 40.1711, -82.4181)
