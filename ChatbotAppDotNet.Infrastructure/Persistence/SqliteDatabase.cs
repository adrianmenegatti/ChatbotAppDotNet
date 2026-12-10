using Microsoft.Data.Sqlite;

namespace ChatbotAppDotNet.Infrastructure.Persistence;

public static class SqliteDatabase
{
    public const string DefaultConnectionString = "Data Source=App_Data/chatbot.db";

    public static string ResolveConnectionString(string? connectionString, string contentRoot)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString ?? DefaultConnectionString);
        // EF migrations and the API resolve relative filenames against the API directory.
        if (builder.DataSource != ":memory:" && builder.Mode != SqliteOpenMode.Memory)
        {
            if (string.IsNullOrWhiteSpace(builder.DataSource))
                throw new InvalidOperationException("The ChatDatabase connection string must specify a data source.");
            builder.DataSource = Path.GetFullPath(builder.DataSource, contentRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(builder.DataSource)!);
        }
        builder.ForeignKeys = true;
        return builder.ToString();
    }
}
