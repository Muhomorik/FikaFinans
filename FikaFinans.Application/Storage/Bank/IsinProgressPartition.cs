using System.Text;
using FikaFinans.Domain.Funds;

namespace FikaFinans.Application.Storage.Bank;

/// <summary>
/// Partition key for <c>IsinProgress</c> rows: one partition per fund company,
/// <c>isin-progress-{slug}</c>. Keeps each partition small enough for Azure Tables'
/// per-partition throughput while SQLite mirrors the same keys.
/// </summary>
public static class IsinProgressPartition
{
    private const string Prefix = "isin-progress-";
    private const string Unknown = Prefix + "unknown";

    /// <summary>
    /// Lower-cases the name, turns <c>&amp;</c> into "and", and collapses every other
    /// non-letter/digit run (spaces, <c>/ \ # ?</c>, punctuation) into a single hyphen.
    /// </summary>
    public static string For(Company company)
    {
        var name = company.Value;
        if (string.IsNullOrWhiteSpace(name))
            return Unknown;

        var slug = new StringBuilder(name.Length);
        foreach (var ch in name.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
                slug.Append(ch);
            else if (ch == '&')
                slug.Append("-and-");
            else
                slug.Append('-');
        }

        var parts = slug.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? Unknown : Prefix + string.Join('-', parts);
    }
}
