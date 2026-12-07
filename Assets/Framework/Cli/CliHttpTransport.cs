using System;
using System.Collections;
using System.Text;
using UnityEngine.Networking;

namespace Framework.Cli
{
    /// <summary>HTTP 轮询传输：UnityWebRequest 只做收发，不碰命令语义。</summary>
    public sealed class CliHttpTransport : ICliTransport
    {
        const int TimeoutSeconds = 10;

        readonly string baseUrl;
        readonly string token;

        public CliHttpTransport(string baseUrl, string token)
        {
            this.baseUrl = baseUrl ?? string.Empty;
            this.token = token ?? string.Empty;
        }

        public string BaseUrl
        {
            get { return baseUrl; }
        }

        public IEnumerator Get(string path, Action<CliHttpResult> done)
        {
            return Send(UnityWebRequest.Get(baseUrl + path), done);
        }

        public IEnumerator Post(string path, string json, Action<CliHttpResult> done)
        {
            UnityWebRequest request = new UnityWebRequest(baseUrl + path, UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(string.IsNullOrEmpty(json) ? "{}" : json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            return Send(request, done);
        }

        IEnumerator Send(UnityWebRequest request, Action<CliHttpResult> done)
        {
            using (request)
            {
                if (request.downloadHandler == null) request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = TimeoutSeconds;
                if (!string.IsNullOrEmpty(token)) request.SetRequestHeader("X-Cli-Token", token);
                yield return request.SendWebRequest();

                CliHttpResult result = new CliHttpResult
                {
                    Ok = request.result == UnityWebRequest.Result.Success,
                    Status = request.responseCode,
                    Body = request.downloadHandler != null ? request.downloadHandler.text : string.Empty,
                    Cursor = ParseInt(request.GetResponseHeader("X-Cursor")),
                    Overflow = request.GetResponseHeader("X-Overflow") == "1",
                    Error = request.result == UnityWebRequest.Result.Success ? null : request.error,
                };
                if (done != null) done(result);
            }
        }

        static int ParseInt(string value)
        {
            int parsed;
            return int.TryParse(value, out parsed) ? parsed : 0;
        }
    }
}
