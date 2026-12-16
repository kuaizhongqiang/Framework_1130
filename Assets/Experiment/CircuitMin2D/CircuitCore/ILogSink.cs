namespace CircuitCore
{
    // Core is engine-free; it never calls Debug.* directly. Hosts inject an ILogSink.
    public interface ILogSink
    {
        void Info(string tag, string message);
        void Warn(string tag, string message);
        void Error(string tag, string message);
    }

    public sealed class NullLogSink : ILogSink
    {
        public static readonly NullLogSink Instance = new NullLogSink();
        public void Info(string tag, string message) { }
        public void Warn(string tag, string message) { }
        public void Error(string tag, string message) { }
    }
}
