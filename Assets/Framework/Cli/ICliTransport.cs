using System;
using System.Collections;

namespace Framework.Cli
{
    /// <summary>一次 HTTP 往返的结果；字段与端点无关，缺失项留默认值。</summary>
    public struct CliHttpResult
    {
        public bool Ok;
        public long Status;
        public string Body;
        public int Cursor;
        public bool Overflow;
        public string Error;
    }

    /// <summary>
    /// 传输抽象：本期只实现 HTTP 轮询（<see cref="CliHttpTransport"/>），
    /// 以后的 sse / stdio / fake 实现同一接口，上层派发与快照逻辑不动（design/cli.md §7）。
    /// </summary>
    public interface ICliTransport
    {
        IEnumerator Get(string path, Action<CliHttpResult> done);

        IEnumerator Post(string path, string json, Action<CliHttpResult> done);
    }
}
