<!--
  STATUS: REFERENCE (2026-12-03). Nothing cloud-side is built. This page
  compares every Azure way of moving a work item or event from one place
  to another, measured against what FikaFinans needs. It does not reopen
  the Queue Storage decision in backend-nav-sync-plan.md — it widens the
  field so the "when to revisit" triggers there have somewhere to point.

  Authoring rules for AI assistants and humans editing this file:
  - DO NOT write code (no C#, no JSON config snippets, no shell).
  - DO use Mermaid diagrams to express architecture and flows.
  - Prices are list prices, rounded, and drift. Every price row says
    "approx." for a reason — check the Azure pricing pages before
    committing to anything that has a monthly floor.
  - Facts about limits and features come from Microsoft Learn; re-verify
    when a row matters to a decision.
  - DO NOT modify other documents from this page. Cross-references are
    one-way: link out, never edit other docs to point back here.
-->

# Azure Messaging Options — Comparison

> **Related:**
>
> - The decision already taken — **Queue Storage** for the NAV front
>   door and the step chain — lives in
>   [backend-nav-sync-plan.md](./backend-nav-sync-plan.md#the-decision--queue-storage-vs-service-bus).
>   This page doesn't overturn it.
> - Why the local Rx bus is "strictly richer" than Queue Storage (fan-out,
>   barriers, in-memory payloads) is in
>   [event-driven-orchestration-plan.md](./event-driven-orchestration-plan.md#what-azure-actually-provides).

## TL;DR

| If you need… | Use | Monthly floor |
| --- | --- | --- |
| A cheap work queue, one consumer per message | **Queue Storage** | none |
| Queue + built-in dead-letter, still no floor | **Service Bus Basic** | none |
| Topics/fan-out, sessions (FIFO), duplicate detection, transactions | **Service Bus Standard** | ~$10 |
| Push "something happened" to many handlers, filtering, Azure system events | **Event Grid (Basic, push)** | none — first 100k ops/month free |
| Telemetry-scale streaming, replay, Kafka | **Event Hubs** | ~$11+ per throughput unit |

For FikaFinans today — ~1,500 tiny messages a day, one producer, one
consumer per hop — **Queue Storage** is still the right answer. The
interesting runner-up isn't Service Bus; it's **Event Grid in front of
Queue Storage**, if fan-out is ever needed (see
[the fan-out escape hatch](#the-fan-out-escape-hatch)).

## The Two Families

Microsoft draws a line between **messages** and **events**, and it's the
most useful first cut:

- **Message** — a unit of work. The sender expects someone to do
  something with it. One consumer takes it; it's then gone.
  *Queue Storage, Service Bus queues.*
- **Event** — a notification that something happened. The publisher
  doesn't care who listens, or whether anyone does.
  *Event Grid (discrete events), Event Hubs (streams of them).*

Service Bus **topics** sit in between: durable messages, but fanned out to
several subscriptions.

FikaFinans' signals are command-shaped — "process this fund" — and are
consumed by exactly one handler. That puts them firmly in the message
family, which is why the event services only show up here as a fan-out
add-on.

```mermaid
flowchart LR
  subgraph msg["Messages — work, one consumer"]
    qs[("Queue Storage")]
    sbq[("Service Bus queue")]
  end
  subgraph pubsub["Durable pub/sub"]
    sbt[("Service Bus topic")]
  end
  subgraph evt["Events — notifications, many listeners"]
    eg(("Event Grid"))
    eh[("Event Hubs")]
  end
  msg -.->|"need fan-out"| pubsub
  pubsub -.->|"need push routing,<br/>Azure system events"| eg
  eg -.->|"need streaming,<br/>replay, millions/sec"| eh
```

## Side-by-Side

### Core behaviour

| | **Queue Storage** | **Service Bus Basic** | **Service Bus Standard** | **Event Grid Basic** (topics, push) | **Event Grid Standard** (namespaces, pull/MQTT) | **Event Hubs Standard** |
| --- | --- | --- | --- | --- | --- | --- |
| Model | Queue | Queue | Queue + topics | Push pub/sub | Pull or push pub/sub, MQTT | Partitioned log |
| Consumer gets it by | Polling | Long-poll (AMQP) | Long-poll (AMQP) | HTTP push to handler | Pull or push | Reads from a checkpoint |
| Fan-out | ❌ | ❌ | ✅ subscriptions | ✅ up to 500 subs/topic | ✅ | ✅ consumer groups |
| Ordering | Best-effort | Best-effort | FIFO via **sessions** | None | None | Per partition |
| Max message size | 64 KB | 256 KB | 256 KB | 1 MB (billed per 64 KB) | 1 MB | 1 MB |
| Retention | Up to **infinite** TTL | Up to 14 days | Configurable | **1 day** | 7 days | 1–7 days |
| Dead-letter | DIY (`-poison` queue) — Functions does it for you | ✅ automatic | ✅ automatic | ✅ to a blob | ✅ | ❌ |
| Duplicate detection | ❌ | ❌ | ✅ | ❌ | ❌ | ❌ |
| Transactions | ❌ | ❌ | ✅ | ❌ | ❌ | ❌ |
| Scheduled delivery | ✅ (initial visibility timeout) | ✅ | ✅ | ❌ | ❌ | ❌ |
| Lease / lock | Visibility timeout, **extendable per message** | Lock, renewable | Lock, renewable | n/a | Lock (pull) | n/a — checkpointing |
| Replay | ❌ | ❌ | ❌ | ❌ | ❌ | ✅ (Capture) |
| Delivery | At-least-once | At-least-once | At-least-once (+ sessions/dedup) | At-least-once | At-least-once | At-least-once |

### Cost (approx. list price — verify before committing)

| Service | Monthly floor | Per-use | FikaFinans load (~45k msgs/month) |
| --- | --- | --- | --- |
| Queue Storage | none | ~$0.0004 per 10k transactions | **≈ $0** |
| Service Bus Basic | none | ~$0.05 per million operations | **≈ $0** |
| Service Bus Standard | **~$10** per namespace | ~$0.80 per million (beyond 13M included) | **~$10** |
| Service Bus Premium | **~$670** per messaging unit | included | don't |
| Event Grid Basic | none | **first 100k ops free**, then ~$0.60 per million | **$0** |
| Event Grid Standard | throughput-unit hourly | per operation | small but non-zero |
| Event Hubs | **~$11** per throughput unit (Basic), more on Standard | ingress events | **~$11+** |

The floors matter more than the per-use rates at this volume. Anything
with a monthly floor costs more than the rest of the pipeline's
messaging put together.

### Hidden cost: idle polling

Queue Storage is pull-only, so an idle queue still costs transactions.
The Functions queue trigger backs off exponentially to a **1-minute max
poll** by default. With nine queues, that's roughly 9 × 43,200 ≈ 390k
polls a month — **about $0.15**. Not a concern, but it's the line item
that would grow if the polling interval were tightened, or the queue
count multiplied.

Event Grid has no idle cost at all, because it pushes.

## Fit Against What FikaFinans Actually Needs

| Requirement (from the plans) | Queue Storage | SB Basic | SB Standard | Event Grid Basic |
| --- | --- | --- | --- | --- |
| Single producer → single consumer per hop | ✅ | ✅ | ✅ | ⚠️ works, but not its shape |
| Thin signal (isin · navDate · runId), far under 64 KB | ✅ | ✅ | ✅ | ✅ |
| **Extend visibility** on contention (no re-enqueue, keeps dequeue count) | ✅ per message | ⚠️ lock renew — capped by the entity's lock duration (≤ 5 min) | ⚠️ same | ❌ no lease |
| Poison handling | ✅ Functions moves the message to `<queue>-poison` after `maxDequeueCount` | ✅ | ✅ | ✅ blob dead-letter |
| Shares the storage account Functions already needs | ✅ | ❌ new resource | ❌ new resource | ❌ new resource |
| Same account as the `IsinProgress` Tables | ✅ | ❌ | ❌ | ❌ |
| Zero monthly floor | ✅ | ✅ | ❌ | ✅ |
| Fan-out (the thing the local Rx bus can do) | ❌ | ❌ | ✅ | ✅ |
| Barrier steps 9/10 (universe-wide fan-in) | ❌ | ❌ | ❌ — none of these do fan-in | ❌ |

Two rows decide it:

- **Extend visibility.** The contention branch in the front-door flow
  pushes the message's visibility forward rather than re-enqueueing it.
  Queue Storage does that per message, for any duration. Service Bus
  can only renew a lock up to the entity's fixed lock duration, which
  makes "come back in 10 minutes" awkward.
- **No new resource.** Queue Storage comes in the storage account the
  Functions app needs anyway, next to the progress table.

Note the last row: **no service on this page solves the barrier
question.** Fan-in for steps 9 and 10 stays a timer trigger plus a table
query, or Durable Functions — that's an orchestration choice, not a
transport choice.

## The Fan-Out Escape Hatch

The orchestration plan warns that the local Rx bus fans out and Queue
Storage doesn't. If fan-out is ever genuinely needed — say a second
consumer that mirrors signals into an analytics store — the backend plan
names Service Bus Standard as the escalation. There's a cheaper one:

```mermaid
flowchart LR
  yr["YieldRacoon<br/>(publisher)"] -->|"publish event"| eg(("Event Grid<br/>custom topic"))
  eg -->|"subscription 1"| q1[("Queue Storage<br/>pipeline-start")]
  eg -->|"subscription 2"| q2[("Queue Storage<br/>analytics-mirror")]
  q1 --> fn1["Front-door Function"]
  q2 --> fn2["Some second consumer"]
```

- Event Grid Basic pushes straight into **storage queues** as a built-in
  handler type, so each consumer keeps its queue — visibility
  extension, poison queues and backpressure all stay the same.
- Cost stays at about zero: first 100k operations a month are free.
- The publisher changes from "post to a queue" to "post an event". The
  consumers don't change at all.
- The cost: Event Grid holds an event for only **1 day** when the
  handler is down, but since the handler is a storage queue, that's
  effectively never a problem.

Service Bus Standard is still the answer if **sessions, duplicate
detection or transactions** become real requirements. Fan-out on its
own doesn't justify $10 a month.

## Ruled Out, and Why

| Option | Why not, for this project |
| --- | --- |
| Service Bus Premium | Dedicated capacity, VNet, 100 MB messages. Hundreds of dollars a month for features nothing here needs. |
| Event Hubs | Built for telemetry at millions of events a second, with replay. Has a per-TU floor, no dead-letter, and checkpoint semantics that fit badly with per-message retry. |
| Event Grid Standard (namespaces / MQTT) | Pull delivery and MQTT are for IoT and high-throughput pub/sub. Throughput-unit billing gives it a floor that Basic doesn't have. |
| Web PubSub / SignalR | Pushing to browsers, not moving work. If the web frontend ever wants live progress, it reads the progress table — see the orchestration plan's "the event stream is a desktop affordance". |
| Durable Functions as transport | It's an orchestrator, not a queue — it runs on Queue Storage underneath. Worth a look for the **barrier** problem, not for hop-to-hop transport. |

## When to Revisit

| Trigger | Move to |
| --- | --- |
| A second consumer needs every signal | Event Grid Basic → one storage queue per consumer |
| Strict per-fund ordering becomes load-bearing | Service Bus Standard with sessions (session = ISIN) |
| Duplicates can no longer be absorbed by the `IsinProgress` anchor check | Service Bus Standard, duplicate detection |
| Payloads have to ride the hop and go past 64 KB | First, don't: claim-check through a blob or the progress row. If that fails, Service Bus |
| Volume reaches telemetry scale (≫ millions/day) | Event Hubs |

## Sources

- [Choose between Event Grid, Event Hubs, and Service Bus](https://learn.microsoft.com/azure/service-bus-messaging/compare-messaging-services)
- [Storage queues and Service Bus queues — compared and contrasted](https://learn.microsoft.com/azure/service-bus-messaging/service-bus-azure-and-service-bus-queues-compared-contrasted)
- [Choose the right Event Grid tier](https://learn.microsoft.com/azure/event-grid/choose-right-tier)
- [Event Grid quotas and limits](https://learn.microsoft.com/azure/event-grid/quotas-limits)
- [Service Bus quotas](https://learn.microsoft.com/azure/service-bus-messaging/service-bus-quotas)
- [Queue Storage trigger — polling and concurrency](https://learn.microsoft.com/azure/azure-functions/functions-bindings-storage-queue-trigger#polling-algorithm)
- Pricing: [Storage](https://azure.microsoft.com/pricing/details/storage/queues/) ·
  [Service Bus](https://azure.microsoft.com/pricing/details/service-bus/) ·
  [Event Grid](https://azure.microsoft.com/pricing/details/event-grid/) ·
  [Event Hubs](https://azure.microsoft.com/pricing/details/event-hubs/)
