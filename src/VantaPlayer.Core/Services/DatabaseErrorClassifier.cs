namespace VantaPlayer.Core.Services;

public enum DatabaseFailure
{
    /// <summary>The file is damaged (SQLITE_CORRUPT / SQLITE_NOTADB, or the integrity check failed). Only this justifies quarantine.</summary>
    Corruption,
    /// <summary>Another process holds the database (SQLITE_BUSY / SQLITE_LOCKED).</summary>
    Locked,
    /// <summary>No permission, read-only file or folder.</summary>
    Permission,
    /// <summary>Disk error, full disk, path problems.</summary>
    IoError,
    /// <summary>The database was written by a newer version of Aven Video Player.</summary>
    NewerVersion,
    /// <summary>Anything else, including failed schema migrations.</summary>
    Other
}

public static class DatabaseErrorClassifier
{
    /// <summary>Maps a SQLite primary result code to a failure category.</summary>
    public static DatabaseFailure FromSqliteCode(int code) => (code & 0xFF) switch
    {
        11 or 26 => DatabaseFailure.Corruption,       // SQLITE_CORRUPT, SQLITE_NOTADB
        5 or 6 => DatabaseFailure.Locked,              // SQLITE_BUSY, SQLITE_LOCKED
        3 or 8 or 23 => DatabaseFailure.Permission,    // SQLITE_PERM, SQLITE_READONLY, SQLITE_AUTH
        10 or 13 or 14 => DatabaseFailure.IoError,     // SQLITE_IOERR, SQLITE_FULL, SQLITE_CANTOPEN
        _ => DatabaseFailure.Other
    };

    public static bool ShouldQuarantine(DatabaseFailure failure) => failure == DatabaseFailure.Corruption;

    /// <summary>A short, non-technical explanation for the user.</summary>
    public static string UserMessage(DatabaseFailure failure) => failure switch
    {
        DatabaseFailure.Corruption => "Your library file was damaged, so Aven Video Player set it aside and started a fresh one. Your videos were not touched.",
        DatabaseFailure.Locked => "Your library is in use by another program, so Aven Video Player is running without saving. Close the other program and restart Aven Video Player.",
        DatabaseFailure.Permission => "Aven Video Player isn't allowed to write to its data folder, so changes won't be saved this time. Your existing library was not changed.",
        DatabaseFailure.IoError => "Aven Video Player couldn't read its data folder (disk problem?), so changes won't be saved this time. Your existing library was not changed.",
        DatabaseFailure.NewerVersion => "Your library was created by a newer version of Aven Video Player, so this version is running without saving to avoid damaging it.",
        _ => "Aven Video Player couldn't open its library, so changes won't be saved this time. Your existing library was not changed."
    };
}
