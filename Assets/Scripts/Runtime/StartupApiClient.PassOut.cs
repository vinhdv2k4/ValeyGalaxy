using System;
using System.Collections;

/// <summary>The letters that follow a night of passing out away from home.</summary>
public sealed partial class StartupApiClient
{
    internal IEnumerator ReadPassOutLetter(int day, Action<OnlineGameSnapshot, string> done) =>
        SendState("/api/game/passout-letter", new PassOutLetterBody { requestId = Guid.NewGuid().ToString(), day = day }, done);

    [Serializable] private sealed class PassOutLetterBody { public string requestId; public int day; }
}
