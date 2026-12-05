import type { NavSyncFundDto, NavSyncGroup } from "@/lib/types";

/**
 * The funds in the chosen group (`null` = all) whose ISIN or name contains the search text.
 * The search ignores case and surrounding spaces. Keeps the backend's order.
 */
export function filterNavSyncFunds(funds: NavSyncFundDto[], group: NavSyncGroup | null, search: string): NavSyncFundDto[] {
  const needle = search.trim().toLowerCase();
  return funds.filter(
    (fund) =>
      (group === null || fund.group === group) &&
      (needle === "" || fund.isin.toLowerCase().includes(needle) || fund.name.toLowerCase().includes(needle)),
  );
}
