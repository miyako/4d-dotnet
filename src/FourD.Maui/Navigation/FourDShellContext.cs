namespace FourD.Maui;

/// <summary>Converts Shell-style route parameters into the immutable navigation context.</summary>
public static class FourDShellRouteContext
{
    public static FourDNavigationContext? FromRoute(IDictionary<string, object?> route)
    {
        if (route.Count == 0) return null;
        var dataClass = (Get(route, "dataClass") ?? Get(route, "dataclass") ?? Get(route, "data_class"))?.ToString();
        if (string.IsNullOrWhiteSpace(dataClass)) return null;
        return new FourDNavigationContext(
            dataClass,
            Get(route, "key") ?? Get(route, "entityPrimaryKey"),
            (Get(route, "relation") ?? Get(route, "relationName"))?.ToString(),
            Get(route, "parentKey") ?? Get(route, "parentPrimaryKey"),
            (Get(route, "parentRelation") ?? Get(route, "parentRelationName"))?.ToString(),
            (Get(route, "parentDataClass") ?? Get(route, "parentDataclass"))?.ToString());
    }

    private static object? Get(IDictionary<string, object?> route, string key)
    {
        foreach (var pair in route)
            if (pair.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
        return null;
    }
}

public static class FourDNavigationExtensions
{
    public static void ApplyTo(this IFourDContextAccessor accessor, FourDNavigationContext? navigation) =>
        accessor.SetNavigation(navigation);
}
