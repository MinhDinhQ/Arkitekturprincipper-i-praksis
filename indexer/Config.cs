using System;
using System.IO;

namespace Indexer;

public class Config
{
    // the folder to be indexed - all .txt files in that folder (and subfolders)
    // will be indexed.
    // Standard: <hjemmemappe>/Desktop/seData copy/medium - kan overskrives med
    // miljøvariablen SEDATA (mappen der indeholder "medium").
    public static string FOLDER = Path.Combine(
        Environment.GetEnvironmentVariable("SEDATA")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop", "seData copy"),
        "medium");
}
