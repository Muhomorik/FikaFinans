import type { NavSyncFundDto, NavSyncOverviewDto, NavSyncStatus, NavSyncStepState } from "@/lib/types";

const DONE: NavSyncStepState[] = ["done", "done", "done", "done", "done", "done", "done", "done"];
/** A run that is at step 6 (Catalyst tagger). */
const AT_STEP_6: NavSyncStepState[] = ["done", "done", "done", "done", "done", "running", "pending", "pending"];

function fund(isin: string, name: string, status: NavSyncStatus): NavSyncFundDto {
  return {
    isin,
    name,
    companyName: "Schroder",
    latestNavDate: "2026-11-27",
    lastAnalysedNavDate: status === "new" ? null : status === "upToDate" ? "2026-11-27" : "2026-11-20",
    status,
    steps: status === "new" ? null : status === "processing" ? AT_STEP_6 : DONE,
  };
}

/**
 * Sample `GET /api/nav-sync` response, used while the backend isn't connected. The funds are the sixteen of the
 * "NAV Sync View" design: weekly NAV on Friday 2026-11-27, last analysis on 2026-11-20, one fund mid-run at step 6.
 * `satisfies` makes the compiler check it against the API types while keeping the literal strings.
 */
export const navSyncOverviewFixture = {
  readAt: "2026-12-03T08:04:00+00:00",
  navCheckedAt: "2026-12-03T06:30:00+00:00",
  company: "Schroder",
  counts: { total: 16, waiting: 3, analysing: 1, upToDate: 12 },
  steps: [
    { number: 1, name: "Data loader" },
    { number: 2, name: "Metrics calculator" },
    { number: 3, name: "Macro analyst" },
    { number: 4, name: "Signal scorer" },
    { number: 5, name: "Macro aligner" },
    { number: 6, name: "Catalyst tagger" },
    { number: 7, name: "Thesis validator" },
    { number: 8, name: "Recommender" },
  ],
  funds: [
    fund("LU0240877869", "Schroder ISF Global Smaller Companies", "changed"),
    fund("LU1713307426", "Schroder ISF China A", "changed"),
    fund("LU1983299162", "Schroder ISF Global Alternative Energy", "new"),
    fund("LU0562313402", "Schroder ISF Frontier Markets Equity", "processing"),
    fund("LU0228659784", "Schroder ISF BIC", "upToDate"),
    fund("LU0106252389", "Schroder ISF Emerging Markets", "upToDate"),
    fund("LU0106817157", "Schroder ISF Emerging Europe", "upToDate"),
    fund("LU0161305163", "Schroder ISF European Value", "upToDate"),
    fund("LU0302445910", "Schroder ISF Global Climate Change Equity", "upToDate"),
    fund("LU0269904917", "Schroder ISF Global Emerging Market Opportunities", "upToDate"),
    fund("LU0256331488", "Schroder ISF Global Energy", "upToDate"),
    fund("LU0557290698", "Schroder ISF Global Sustainable Growth", "upToDate"),
    fund("LU0140636845", "Schroder ISF Greater China", "upToDate"),
    fund("LU0959626531", "Schroder ISF Indian Opportunities", "upToDate"),
    fund("LU0323591593", "Schroder ISF QEP Global Quality", "upToDate"),
    fund("LU0270814014", "Schroder ISF Taiwanese Equity", "upToDate"),
  ],
} satisfies NavSyncOverviewDto;
