/** Mirrors `PingApi` in FikaFinans.FunctionApp. `utc` is a DateTimeOffset → ISO 8601 with offset. */
export interface PingResponse {
  status: string;
  utc: string;
}

/*
 * NAV Sync: `GET /api/nav-sync`.
 *
 * This is the shape proposed by the "NAV Sync View" design (Web tab, "The API"). The C# side is NOT reshaped
 * yet: today `NavSyncOverviewDto` (FikaFinans.FunctionApp/Dtos/Application/NavSyncOverviewDto.cs) still speaks
 * WPF (`willRaise`, `inRun`, `lastProcessedNavDate`, `companyFilter`) and has no step states. The DTO must be
 * changed to match these types before the page is pointed at the real endpoint.
 */

/**
 * Where a fund stands. C# `NavSyncStatusKind`, camelCased on the wire.
 *
 * - `new`: the pipeline has never analysed the fund.
 * - `changed`: YieldRaccoon has a newer NAV than the pipeline last finished.
 * - `processing`: a pipeline run is going for the fund.
 * - `upToDate`: the pipeline has finished the fund's latest NAV.
 */
export type NavSyncStatus = "new" | "changed" | "processing" | "upToDate";

/** State of one pipeline step (1 to 8) for one fund. `pending` = not run yet. */
export type NavSyncStepState = "done" | "running" | "failed" | "pending";

/** One of the eight per-fund pipeline steps. Sent once at the top level, not per fund. */
export interface NavSyncStepDto {
  /** 1 to 8. */
  number: number;
  /** Display name, e.g. "Data loader". Used in the step dots' tooltips. */
  name: string;
}

/** Fund counts per filter pill. */
export interface NavSyncCountsDto {
  /** Every fund in the overview. */
  total: number;
  /** New NAV, or never analysed. */
  waiting: number;
  /** A pipeline run is going. */
  analysing: number;
  /** The latest NAV is analysed. */
  upToDate: number;
}

/** One fund row of the NAV Sync overview. */
export interface NavSyncFundDto {
  /** The fund's ISIN. */
  isin: string;
  /** Fund display name. */
  name: string;
  /** Fund company. */
  companyName: string;
  /** Latest NAV date in YieldRaccoon. C# `DateOnly` → `yyyy-MM-dd`, a trading day with no time part. */
  latestNavDate: string;
  /** NAV date the pipeline last finished, or `null` if never. `yyyy-MM-dd`. */
  lastAnalysedNavDate: string | null;
  /** Why the fund is in its filter group. */
  status: NavSyncStatus;
  /**
   * One state per entry of the top-level `steps`: the current run while `processing`, otherwise the last run.
   * `null` when the fund was never run.
   */
  steps: NavSyncStepState[] | null;
}

/** The body of `GET /api/nav-sync`. */
export interface NavSyncOverviewDto {
  /** When the overview was read. C# `DateTimeOffset` → ISO 8601 with offset (UTC). */
  readAt: string;
  /** The company the funds are filtered to, or `null` for all companies. */
  company: string | null;
  /** How many funds sit in each filter group. */
  counts: NavSyncCountsDto;
  /** The eight per-fund pipeline steps, in order. */
  steps: NavSyncStepDto[];
  /** One row per fund. */
  funds: NavSyncFundDto[];
}
