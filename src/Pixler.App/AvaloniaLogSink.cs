using Avalonia.Logging;
using Serilog;
using AvaloniaLevel = Avalonia.Logging.LogEventLevel;

namespace Pixler.App;

/// <summary>
/// Routes Avalonia binding/style warnings into the Serilog pipeline so runtime
/// problems show up in the log instead of disappearing into the debug output.
/// </summary>
internal sealed class AvaloniaLogSink : ILogSink
{
    public bool IsEnabled(AvaloniaLevel level, string area) => level >= AvaloniaLevel.Warning;

    public void Log(AvaloniaLevel level, string area, object? source, string messageTemplate)
    {
        Write(level, area, source, messageTemplate);
    }

    public void Log(AvaloniaLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
        Write(level, area, source, messageTemplate, propertyValues);
    }

    private static void Write(AvaloniaLevel level, string area, object? source, string messageTemplate, object?[]? values = null)
    {
        var message = messageTemplate;
        if (values is { Length: > 0 })
        {
            try
            {
                message = string.Format(System.Globalization.CultureInfo.InvariantCulture, messageTemplate, values);
            }
            catch (FormatException)
            {
                message = $"{messageTemplate} [{string.Join(", ", values)}]";
            }
        }

        var serilogLevel = level switch
        {
            AvaloniaLevel.Error => Serilog.Events.LogEventLevel.Error,
            AvaloniaLevel.Warning => Serilog.Events.LogEventLevel.Warning,
            _ => Serilog.Events.LogEventLevel.Debug,
        };

        Serilog.Log.Write(serilogLevel, "[Avalonia:{Area}] {SourceType}: {Message}", area, source?.GetType().Name ?? "unknown", message);
    }
}
