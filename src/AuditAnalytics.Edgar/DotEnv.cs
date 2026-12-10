namespace AuditAnalytics.Edgar;

/// <summary>Reads one setting from the environment, or else from a KEY="value" line in .env (gitignored, hard rule 3).</summary>
public static class DotEnv
{
    public static string? Get(string key, string envFile)
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(key);
        if (!string.IsNullOrWhiteSpace(fromEnvironment) || !File.Exists(envFile))
        {
            return fromEnvironment;
        }

        foreach (var raw in File.ReadLines(envFile))
        {
            var line = raw.Trim();
            if (line.StartsWith('#') || !line.StartsWith(key + "=", StringComparison.Ordinal))
            {
                continue;
            }

            return line[(key.Length + 1)..].Trim().Trim('"');
        }

        return null;
    }
}
