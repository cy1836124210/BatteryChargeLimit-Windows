using System;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace BatteryChargeLimit.Core
{
    /// <summary>Talks to the guard service over a local named pipe. Requires no elevation.</summary>
    public static class ServiceClient
    {
        public static PipeResponse Send(PipeRequest request, out bool connected, int connectTimeoutMs)
        {
            connected = false;
            if (request == null) request = new PipeRequest();

            try
            {
                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", AppInfo.PipeName, PipeDirection.InOut, PipeOptions.None))
                {
                    pipe.Connect(connectTimeoutMs);
                    connected = true;

                    UTF8Encoding utf8 = new UTF8Encoding(false);
                    StreamWriter writer = new StreamWriter(pipe, utf8);
                    writer.AutoFlush = true;
                    StreamReader reader = new StreamReader(pipe, utf8);

                    writer.WriteLine(Json.Serialize(request));
                    string line = reader.ReadLine();
                    if (string.IsNullOrEmpty(line))
                    {
                        PipeResponse empty = new PipeResponse();
                        empty.Ok = false;
                        empty.Error = "后台服务返回了空响应";
                        return empty;
                    }

                    PipeResponse response = Json.Deserialize<PipeResponse>(line);
                    if (response == null)
                    {
                        PipeResponse empty = new PipeResponse();
                        empty.Ok = false;
                        empty.Error = "后台服务响应格式无效";
                        return empty;
                    }
                    return response;
                }
            }
            catch (TimeoutException)
            {
                connected = false;
                return ConnectionFailure("连接后台守护服务超时");
            }
            catch (Exception ex)
            {
                connected = false;
                return ConnectionFailure("无法连接后台守护服务：" + ex.Message);
            }
        }

        private static PipeResponse ConnectionFailure(string message)
        {
            PipeResponse response = new PipeResponse();
            response.Ok = false;
            response.Error = message;
            return response;
        }

        public static PipeResponse Status(out bool connected)
        {
            PipeRequest request = new PipeRequest();
            request.Cmd = "status";
            return Send(request, out connected, 1200);
        }

        public static PipeResponse SetLimit(int limit, out bool connected)
        {
            PipeRequest request = new PipeRequest();
            request.Cmd = "set";
            request.Limit = limit;
            return Send(request, out connected, 1500);
        }

        public static PipeResponse SetAutoApply(bool enabled, out bool connected)
        {
            PipeRequest request = new PipeRequest();
            request.Cmd = "setautoapply";
            request.Enabled = enabled;
            return Send(request, out connected, 1500);
        }

        public static PipeResponse Reapply(out bool connected)
        {
            PipeRequest request = new PipeRequest();
            request.Cmd = "reapply";
            return Send(request, out connected, 1500);
        }

        public static PipeResponse SelfTest(out bool connected)
        {
            PipeRequest request = new PipeRequest();
            request.Cmd = "selftest";
            return Send(request, out connected, 2500);
        }

        public static PipeResponse SetPerfMode(int mode, out bool connected)
        {
            PipeRequest request = new PipeRequest();
            request.Cmd = "setperf";
            request.Mode = mode;
            return Send(request, out connected, 1500);
        }
    }
}
