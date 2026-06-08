using System.Collections.ObjectModel;
using SCL.Core.Models;

namespace SCL.Core.Services;

public class LogService
{
    public ObservableCollection<LogEntry> Logs { get; } = [];
    public event Action<LogEntry>? OnLogAdded;

    public void Info(string message) => Add(message, LogLevel.Info);
    public void Warn(string message) => Add(message, LogLevel.Warning);
    public void Error(string message) => Add(message, LogLevel.Error);
    public void Game(string message) => Add(message, LogLevel.Game);
    public void GameError(string message) => Add(message, LogLevel.GameError);

    private void Add(string message, LogLevel level)
    {
        var entry = new LogEntry { Message = message, Level = level };
        Logs.Add(entry);
        OnLogAdded?.Invoke(entry);

        // Keep max 1000 lines
        while (Logs.Count > 1000)
            Logs.RemoveAt(0);
    }

    public void Clear() => Logs.Clear();
}
