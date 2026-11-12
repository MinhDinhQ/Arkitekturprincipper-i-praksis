using System;

namespace Shared
{
    /// <summary>
    /// Standardplaceringer, som bruges af indexeren. Kan overskrives med
    /// miljøvariablerne SQLITE_DATABASE og POSTGRES_DATABASE.
    /// SearchAPI læser i stedet sine databaser fra appsettings.json.
    /// </summary>
    public class Paths
    {
        public static readonly string SQLITE_DATABASE =
            Environment.GetEnvironmentVariable("SQLITE_DATABASE")
            ?? "/Users/minhdinh/Desktop/Arkitekturprincipper-i-praksis/Data/searchDBmedium.db";

        // set correct password
        public static readonly string POSTGRES_DATABASE =
            Environment.GetEnvironmentVariable("POSTGRES_DATABASE")
            ?? "Server=127.0.0.1:5432;User Id=postgres;Password=XXXX;database=searchmedium";
    }
}
