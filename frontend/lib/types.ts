/** Mirrors `PingApi` in FikaFinans.FunctionApp. `utc` is a DateTimeOffset → ISO 8601 with offset. */
export interface PingResponse {
  status: string;
  utc: string;
}

/**
 * Mirrors the C# enum `NavSyncStatusKind` (FikaFinans.Application/Pipeline/Signals/NavSyncStatusKind.cs),
 * camelCased on the wire by `NavSyncOverviewDto`.
 *
 * - `new`: the pipeline has never processed the fund.
 * - `changed`: YieldRaccoon has a newer NAV date than the pipeline last finished.
 * - `processing`: a pipeline run is going for the fund.
 * - `upToDate`: the pipeline has finished the fund's latest NAV.
 */
export type NavSyncStatus = "new" | "changed" | "processing" | "upToDate";

/**
 * Mirrors the C# enum `NavSyncFundGroup` (FikaFinans.Application/Pipeline/Signals/NavSyncFundGroup.cs),
 * camelCased on the wire. `new` and `changed` → `willRaise`, `processing` → `inRun`, `upToDate` → `upToDate`.
 */
export type NavSyncGroup = "willRaise" | "inRun" | "upToDate";

/**
 * Mirrors the C# record `NavSyncCountsDto`
 * (FikaFinans.FunctionApp/Dtos/Application/NavSyncOverviewDto.cs): fund counts per group.
 */
export interface NavSyncCountsDto {
  /** Every fund in the overview. */
  total: number;
  /** New or changed NAV: Raise would signal them. */
  willRaise: number;
  /** Being processed by a pipeline run. */
  inRun: number;
  /** Already processed at the latest NAV. */
  upToDate: number;
}

/**
 * Mirrors the C# record `NavSyncFundDto`
 * (FikaFinans.FunctionApp/Dtos/Application/NavSyncOverviewDto.cs): one fund row of the overview.
 */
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
  lastProcessedNavDate: string | null;
  /** Why the fund is in its group. */
  status: NavSyncStatus;
  /** Which filter bucket the fund belongs to. */
  group: NavSyncGroup;
}

/**
 * Mirrors the C# record `NavSyncOverviewDto`
 * (FikaFinans.FunctionApp/Dtos/Application/NavSyncOverviewDto.cs), the body of `GET /api/nav-sync`.
 */
export interface NavSyncOverviewDto {
  /** When the overview was read. C# `DateTimeOffset` → ISO 8601 with offset (UTC). */
  readAt: string;
  /** The company the funds are filtered to, or `null` for all. */
  companyFilter: string | null;
  /** How many funds sit in each group. */
  counts: NavSyncCountsDto;
  /** One row per fund, in the detector's order. */
  funds: NavSyncFundDto[];
}
