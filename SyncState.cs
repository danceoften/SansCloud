using System;
using System.Collections.Generic;

public class SyncState
{
    public Dictionary<string, DateTime> LastSyncByFolder { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
