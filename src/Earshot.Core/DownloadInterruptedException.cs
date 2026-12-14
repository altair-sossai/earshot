namespace Earshot.Core;

/// <summary>A download whose connection dropped (or went silent) halfway: trying again is enough.</summary>
public sealed class DownloadInterruptedException(string message, Exception? inner = null) : IOException(message, inner);
