using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AioTieba4DotNet;

/// <summary>
///     管理贴吧客户端共用的日志工厂。
/// </summary>
public static class TiebaLogging
{
    private static readonly object SyncRoot = new();
    private static ILoggerFactory _factory = NullLoggerFactory.Instance;

    /// <summary>
    ///     获取当前使用的日志工厂。
    /// </summary>
    /// <value>初始值为 <see cref="NullLoggerFactory.Instance" />。</value>
    public static ILoggerFactory Factory
    {
        get
        {
            lock (SyncRoot)
            {
                return _factory;
            }
        }
    }

    /// <summary>
    ///     从当前工厂获取指定类别的日志记录器。
    /// </summary>
    /// <param name="categoryName">日志类别名称。</param>
    /// <returns>指定类别的日志记录器。</returns>
    public static ILogger GetLogger(string categoryName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(categoryName);
        return Factory.CreateLogger(categoryName);
    }

    /// <summary>
    ///     从当前工厂获取以指定类型为类别的日志记录器。
    /// </summary>
    /// <typeparam name="TCategoryName">用作日志类别的类型。</typeparam>
    /// <returns>该类型对应的日志记录器。</returns>
    public static ILogger<TCategoryName> GetLogger<TCategoryName>()
    {
        return Factory.CreateLogger<TCategoryName>();
    }

    /// <summary>
    ///     释放当前日志工厂，并用写入指定文件的新工厂替换它。
    /// </summary>
    /// <param name="filePath">要追加写入的日志文件路径。</param>
    /// <param name="minimumLevel">记录的最低日志级别，默认为 <see cref="LogLevel.Information" />。</param>
    /// <returns>新启用的文件日志工厂。</returns>
    public static ILoggerFactory EnableFileLog(string filePath, LogLevel minimumLevel = LogLevel.Information)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        lock (SyncRoot)
        {
            _factory.Dispose();
            _factory = LoggerFactory.Create(builder =>
            {
                builder.ClearProviders();
                builder.SetMinimumLevel(minimumLevel);
                builder.AddProvider(new FileLoggerProvider(filePath, minimumLevel));
            });

            return _factory;
        }
    }

    /// <summary>
    ///     释放当前日志工厂并恢复为空日志工厂。
    /// </summary>
    public static void Reset()
    {
        lock (SyncRoot)
        {
            _factory.Dispose();
            _factory = NullLoggerFactory.Instance;
        }
    }

    internal sealed class FileLoggerProvider(string filePath, LogLevel minimumLevel) : ILoggerProvider
    {
        private readonly ConcurrentDictionary<string, FileLogger> _loggers = new(StringComparer.Ordinal);

        public ILogger CreateLogger(string categoryName)
        {
            return _loggers.GetOrAdd(categoryName, name => new FileLogger(filePath, name, minimumLevel));
        }

        public void Dispose()
        {
        }
    }

    private sealed class FileLogger(string filePath, string categoryName, LogLevel minimumLevel) : ILogger
    {
        private static readonly object FileLock = new();

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            return NullScope.Instance;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel >= minimumLevel;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (!IsEnabled(logLevel))
                return;

            var message = formatter(state, exception);
            var line = new StringBuilder()
                .Append(DateTimeOffset.UtcNow.ToString("O"))
                .Append(' ')
                .Append('[').Append(logLevel).Append(']')
                .Append(' ')
                .Append(categoryName)
                .Append(": ")
                .Append(message);

            if (exception is not null)
                line.Append(" | ").Append(exception.GetType().Name).Append(": ").Append(exception.Message);

            lock (FileLock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
                File.AppendAllText(filePath, line.AppendLine().ToString(), Encoding.UTF8);
            }
        }
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }
}
