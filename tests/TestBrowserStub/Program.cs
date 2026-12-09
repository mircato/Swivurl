// Fake "browser" used by integration tests: records the exact argv it received.
var outFile = Environment.GetEnvironmentVariable("SWIVURL_STUB_OUT");
if (!string.IsNullOrEmpty(outFile))
    File.WriteAllLines(outFile, args);
