import { groupOf, type NavSyncGroup } from "@/lib/nav-sync/format";
import type { NavSyncFundDto } from "@/lib/types";

const GROUP_ORDER: Record<NavSyncGroup, number> = { waiting: 0, analysing: 1, upToDate: 2 };

/**
 * The funds in the chosen group (`null` = all) whose ISIN or name contains the search text, sorted
 * Waiting first, then Analysing, then Up to date, and by name within each. The search ignores case and
 * surrounding spaces.
 */
export function filterNavSyncFunds(funds: NavSyncFundDto[], group: NavSyncGroup | null, search: string): NavSyncFundDto[] {
  const needle = search.trim().toLowerCase();
  return funds
    .filter(
      (fund) =>
        (group === null || groupOf(fund.status) === group) &&
        (needle === "" || fund.isin.toLowerCase().includes(needle) || fund.name.toLowerCase().includes(needle)),
    )
    .sort((a, b) => GROUP_ORDER[groupOf(a.status)] - GROUP_ORDER[groupOf(b.status)] || a.name.localeCompare(b.name));
}
