using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

// The portable builder runs this on the exact executable it ships. Never
// write unframed text when Chromium supplies its extension origin.
if (args is ["--check-native"])
{
    if (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)
        Environment.ExitCode = 1;
    else
#if CAPTION_TEST
        Console.WriteLine("BrimDeck.Captions NativeAOT Test");
#else
        Console.WriteLine("BrimDeck.Captions NativeAOT");
#endif
    return;
}

// Chromium frames stdin with a little-endian length. BrimDeck reads one JSON object per line.
// Drop frames while the island is unavailable, never queue stale caption text.
#if CAPTION_TEST
const string PipeName = "BrimDeck.Lyrics.Test";
#else
const string PipeName = "BrimDeck.Lyrics.v1";
#endif
using var input = Console.OpenStandardInput();
var header = new byte[4];
var data = new byte[8192];
NamedPipeClientStream? pipe = null;
try
{
    while (true)
    {
        input.ReadExactly(header);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length < 2 || length >= data.Length) break;
        input.ReadExactly(data, 0, length);
        if (data.AsSpan(0, length).ContainsAny((byte)'\r', (byte)'\n')) continue;
        using var frame = JsonDocument.Parse(data.AsMemory(0, length));
        if (frame.RootElement.ValueKind != JsonValueKind.Object) continue;
        data[length] = (byte)'\n';
        try
        {
            if (pipe is null)
            {
                pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out,
                    PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
                pipe.Connect(100);
            }
            using var timeout = new CancellationTokenSource(250);
            await pipe.WriteAsync(data.AsMemory(0, length + 1), timeout.Token);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            pipe?.Dispose();
            pipe = null;
        }
    }
}
catch (Exception ex) when (ex is IOException or JsonException) { }
finally { pipe?.Dispose(); }
