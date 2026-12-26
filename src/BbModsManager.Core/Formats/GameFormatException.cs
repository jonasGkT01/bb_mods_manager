namespace BbModsManager.Core.Formats;

/// <summary>A game file does not have the structure the program expects.</summary>
public sealed class GameFormatException(string message, Exception? inner = null)
    : Exception(message, inner);
