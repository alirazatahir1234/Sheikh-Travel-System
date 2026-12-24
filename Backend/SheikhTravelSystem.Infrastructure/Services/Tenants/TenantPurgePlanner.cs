namespace SheikhTravelSystem.Infrastructure.Services.Tenants;

public sealed record PurgeTableInfo(string Schema, string Name, bool HasTenantId, bool HasDeleteTrigger)
{
    public string Key => Schema + "." + Name;
}

public sealed record PurgeForeignKey(
    string Name,
    string ChildSchema, string ChildTable, string ChildColumn, bool ChildNullable,
    string ParentSchema, string ParentTable, string ParentColumn,
    int ColumnCount)
{
    public string ChildKey => ChildSchema + "." + ChildTable;
    public string ParentKey => ParentSchema + "." + ParentTable;
}

public sealed record PurgeDeleteStep(string TableKey, string QuotedTable, string Where);

public sealed record PurgeClearStep(string TableKey, string QuotedTable, string Column, string Where, string Reason);

public sealed record PurgeBlockerCheck(string CountSql, string Message);

public sealed record TenantPurgePlan(
    IReadOnlyList<PurgeDeleteStep> DeleteOrder,
    IReadOnlyList<PurgeClearStep> Clears,
    IReadOnlyList<PurgeBlockerCheck> Checks,
    IReadOnlyList<string> KeptTenantTables,
    IReadOnlyList<string> StructuralBlockers);

/// <summary>
/// Works out how to remove one company's rows from the database's own structure, so a new table is covered
/// without a code change. Pure logic; the SQL it returns always filters on the <c>@TenantId</c> parameter.
/// </summary>
public static class TenantPurgePlanner
{
    public static readonly IReadOnlySet<string> KeptTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Tenants",
        "AuditEvents", "SecurityAuditLogs",
        "TenantSubscriptions", "SubscriptionEvents", "SubscriptionOverrides", "TenantSubscriptionAddOns", "SubscriptionChangeRequests",
        "SubscriptionOutbox", "SubscriptionLifecycleRuns", "SubscriptionMigrationReview",
        "TenantInvoices", "TenantBilling", "TenantBillingHistory", "DeviceLicences",
        "__MigrationHistory", "SchemaMigrations"
    };

    private const int MaxDerivedDepth = 6;

    public static TenantPurgePlan Build(IReadOnlyList<PurgeTableInfo> tables, IReadOnlyList<PurgeForeignKey> foreignKeys)
    {
        var byKey = tables.ToDictionary(t => t.Key, StringComparer.OrdinalIgnoreCase);
        bool IsKept(PurgeTableInfo t) => KeptTables.Contains(t.Name) || t.HasDeleteTrigger;

        var where = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var tenantOwned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tables.Where(t => t.HasTenantId && !IsKept(t)))
        {
            where[t.Key] = "[TenantId] = @TenantId";
            tenantOwned.Add(t.Key);
        }

        for (var depth = 0; depth < MaxDerivedDepth; depth++)
        {
            var added = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in foreignKeys
                         .Where(fk => fk.ColumnCount == 1 && !fk.ChildNullable
                                      && where.ContainsKey(fk.ParentKey) && !where.ContainsKey(fk.ChildKey)
                                      && byKey.TryGetValue(fk.ChildKey, out var child)
                                      && !child.HasTenantId && !IsKept(child))
                         .GroupBy(fk => fk.ChildKey, StringComparer.OrdinalIgnoreCase))
            {
                added[group.Key] = string.Join(" OR ", group.Select(fk => "(" + InParent(fk, where) + ")"));
            }
            if (added.Count == 0) break;
            foreach (var (k, w) in added) where[k] = w;
        }

        var clears = new List<PurgeClearStep>();
        var checks = new List<PurgeBlockerCheck>();
        var structural = new List<string>();

        foreach (var fk in foreignKeys.Where(fk => where.ContainsKey(fk.ParentKey)))
        {
            if (!byKey.TryGetValue(fk.ChildKey, out var child)) continue;
            var childDoomed = where.ContainsKey(fk.ChildKey);
            var quotedChild = Quote(child);

            if (fk.ColumnCount > 1)
            {
                if (!childDoomed)
                    structural.Add($"{child.Name} has a multi-column link ({fk.Name}) to {fk.ParentTable}; it must be handled by hand.");
                continue;
            }

            var inParent = InParent(fk, where);
            if (childDoomed)
            {
                if (tenantOwned.Contains(fk.ChildKey))
                {
                    checks.Add(new PurgeBlockerCheck(
                        $"SELECT COUNT_BIG(*) FROM {quotedChild} WHERE ([TenantId] IS NULL OR [TenantId] <> @TenantId) AND ({inParent})",
                        $"rows in {child.Name} belonging to another company point at this company's {fk.ParentTable}."));
                }
                continue;
            }

            if (fk.ChildNullable)
            {
                clears.Add(new PurgeClearStep(child.Key, quotedChild, fk.ChildColumn,
                    $"{Col(fk.ChildColumn)} IS NOT NULL AND ({inParent})",
                    $"{child.Name}.{fk.ChildColumn} → {fk.ParentTable}"));
            }
            else
            {
                checks.Add(new PurgeBlockerCheck(
                    $"SELECT COUNT_BIG(*) FROM {quotedChild} WHERE {inParent}",
                    $"rows in {child.Name} (kept) cannot exist without this company's {fk.ParentTable}."));
            }
        }

        var doomed = where.Keys.ToList();
        var edges = foreignKeys
            .Where(fk => where.ContainsKey(fk.ChildKey) && where.ContainsKey(fk.ParentKey))
            .ToList();
        var hard = edges.Where(fk => !(fk.ChildNullable && fk.ColumnCount == 1)).ToList();

        foreach (var fk in edges.Where(fk => fk.ChildNullable && fk.ColumnCount == 1))
        {
            var selfOrCycle = string.Equals(fk.ChildKey, fk.ParentKey, StringComparison.OrdinalIgnoreCase)
                              || Reaches(fk.ParentKey, fk.ChildKey, edges);
            if (!selfOrCycle) { hard.Add(fk); continue; }

            var child = byKey[fk.ChildKey];
            clears.Add(new PurgeClearStep(child.Key, Quote(child), fk.ChildColumn,
                $"{Col(fk.ChildColumn)} IS NOT NULL AND ({where[fk.ChildKey]})",
                $"{child.Name}.{fk.ChildColumn} → {fk.ParentTable} (circular link)"));
        }

        var order = TopologicalChildrenFirst(doomed, hard, out var cycle);
        if (cycle.Count > 0)
            structural.Add("These tables point at each other with required links, so no delete order exists: "
                           + string.Join(", ", cycle.Select(k => byKey[k].Name)) + ".");

        var steps = order.Select(k => new PurgeDeleteStep(k, Quote(byKey[k]), where[k])).ToList();
        var keptTenantTables = tables.Where(t => t.HasTenantId && IsKept(t)).Select(t => t.Key).ToList();

        return new TenantPurgePlan(steps, clears, checks, keptTenantTables, structural);
    }

    private static string InParent(PurgeForeignKey fk, IReadOnlyDictionary<string, string> where) =>
        $"{Col(fk.ChildColumn)} IN (SELECT {Col(fk.ParentColumn)} FROM {Quote(fk.ParentSchema, fk.ParentTable)} WHERE {where[fk.ParentKey]})";

    private static bool Reaches(string from, string to, IReadOnlyList<PurgeForeignKey> edges)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { from };
        var stack = new Stack<string>([from]);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (string.Equals(node, to, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var e in edges.Where(e => string.Equals(e.ChildKey, node, StringComparison.OrdinalIgnoreCase)))
                if (seen.Add(e.ParentKey)) stack.Push(e.ParentKey);
        }
        return false;
    }

    private static List<string> TopologicalChildrenFirst(
        IReadOnlyList<string> nodes, IReadOnlyList<PurgeForeignKey> edges, out List<string> cycle)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var incoming = nodes.ToDictionary(n => n, _ => 0, comparer);
        foreach (var e in edges.Where(e => !comparer.Equals(e.ChildKey, e.ParentKey)))
            incoming[e.ParentKey]++;

        var ready = new SortedSet<string>(nodes.Where(n => incoming[n] == 0), comparer);
        var order = new List<string>();
        while (ready.Count > 0)
        {
            var node = ready.Min!;
            ready.Remove(node);
            order.Add(node);
            foreach (var e in edges.Where(e => comparer.Equals(e.ChildKey, node) && !comparer.Equals(e.ChildKey, e.ParentKey)))
                if (--incoming[e.ParentKey] == 0) ready.Add(e.ParentKey);
        }

        cycle = nodes.Where(n => !order.Contains(n, comparer)).ToList();
        return order;
    }

    public static string Quote(PurgeTableInfo t) => Quote(t.Schema, t.Name);

    public static string Quote(string schema, string name) => $"{Col(schema)}.{Col(name)}";

    public static string Col(string name) => "[" + name.Replace("]", "]]") + "]";
}
