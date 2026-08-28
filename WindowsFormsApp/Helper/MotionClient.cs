using System;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WindowsFormsApp.Helper {
    public static class MotionClient {
        /// <summary>
        /// 向X86运动控制服务发送指令
        /// </summary>
        /// <param name="command">指令字符串（如：MoveX|100|50）</param>
        /// <returns>执行结果</returns>
        public static string SendMotionCommand(string command) {
            try {
                using (var pipeClient = new NamedPipeClientStream(
                    ".",                // 本地计算机
                    "LaisaiMotionPipe", // 管道名称（和辅助进程一致）
                    PipeDirection.InOut,
                    PipeOptions.None)) {
                    pipeClient.Connect(3000);

                    // 发送指令
                    byte[] cmdBytes = Encoding.UTF8.GetBytes(command);
                    pipeClient.Write(cmdBytes, 0, cmdBytes.Length);

                    // 读取返回结果
                    byte[] buffer = new byte[1024];
                    int bytesRead = pipeClient.Read(buffer, 0, buffer.Length);
                    return Encoding.UTF8.GetString(buffer, 0, bytesRead);
                }
            } catch (Exception ex) {
                return $"通信失败：{ex.Message}";
            }
        }

    }
}
