﻿using Leadshine.SMC.IDE.Motion;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
namespace LaisaiMotionService {
    public class Program {
        private static ushort _ConnectNo = 0; // 连接编号，固定为0即可
        private static short ret = 0;
        private static readonly string _ethIp = "192.168.2.11"; // SMC606的IP地址
        private static readonly uint _ethPort = 8000; // 雷赛以太网默认端口（SMC606固定8000）

        // 获取指定轴的速度
        private static double GetAxisSpeed(ushort axis) {
            if (axis == 0) {
                return 22000; // X轴速度
            } else if (axis == 1) {
                return 8500; // Y轴速度
            } else {
                return 22000; // Z轴速度
            }
        }
        [STAThread]
        static void Main(string[] args) {
            // 检查是否已有相同进程在运行
            string processName = System.Diagnostics.Process.GetCurrentProcess().ProcessName;
            System.Diagnostics.Process[] processes = System.Diagnostics.Process.GetProcessesByName(processName);
            if (processes.Length > 1) {
                Console.WriteLine("已有相同进程在运行，退出...");
                //关掉这个processName线程
                //System.Diagnostics.Process.GetCurrentProcess().Kill();
                return;
            }
            // 启动命名管道服务
            using (var pipeServer = new NamedPipeServerStream(
                "LaisaiMotionPipe",
                PipeDirection.InOut,
                1,
                PipeTransmissionMode.Byte)) {

                while (true) {
                    try {
                        // 等待主进程连接
                        pipeServer.WaitForConnection();

                        // 读取主进程指令
                        byte[] buffer = new byte[1024];
                        int bytesRead = pipeServer.Read(buffer, 0, buffer.Length);
                        string cmd = Encoding.UTF8.GetString(buffer, 0, bytesRead);

                        // 解析指令并执行
                        string result = ExecuteMotionCommand(cmd);

                        // 返回执行结果
                        byte[] response = Encoding.UTF8.GetBytes(result);
                        pipeServer.Write(response, 0, response.Length);
                    } catch (Exception ex) {
                        // 异常返回
                        byte[] error = Encoding.UTF8.GetBytes($"错误：{ex.Message}");
                        pipeServer.Write(error, 0, error.Length);
                    } finally {
                        try {
                            // 断开连接，准备接受下一个连接
                            pipeServer.Disconnect();
                        } catch {
                            // 忽略断开连接的错误
                        }
                    }
                }
            }
        }
        /// <summary>
        /// 解析并执行运动指令
        /// 指令格式：指令名|参数1|参数2|...
        /// 示例：MoveX|100|50 （轴0移动到100位置，速度50）
        /// </summary>
        private static string ExecuteMotionCommand(string cmd) {
            string[] parts = cmd.Split('|');
            if (parts.Length == 0) return "false|无效指令";

            try {
                switch (parts[0]) {
                    case "Init":
                        try {
                            short iret = LTSMC.smc_board_init(_ConnectNo, 2, "192.168.2.11", 0);
                            if (iret == 0) {
                                return $"true|运动控制器已连接：{_ethIp}";

                            }
                        } catch (Exception ex) {
                            return $"false|运动控制器连接错误:" + ex.Message;
                        }
                        return "true|"; // 添加返回语句
                        break;
                    case "Zhiling":
                        for (ushort i = 0; i < 3; i++) {
                            ushort axis = Convert.ToByte(i);
                            LTSMC.smc_set_position_unit(_ConnectNo, axis, 0);//位置清零
                        }
                        return "true|"; // 添加返回语句
                        break;
                    case "Huiyuandian":
                        try {
                            for (ushort i = 0; i < 3; i++) {
                                ushort axis = Convert.ToByte(i);
                                ushort dir = Convert.ToByte(i);
                                double start = 0;
                                double speed = GetAxisSpeed(axis);
                                double stop = 10;
                                double acc = 0.1;
                                double dec = 0.1;
                                double offset = decimal.ToDouble(0);
                                LTSMC.smc_set_pulse_outmode(_ConnectNo, axis, 0);//设置脉冲模式
                                LTSMC.smc_set_equiv(_ConnectNo, axis, 1);//设置脉冲当量
                                LTSMC.smc_set_alm_mode(_ConnectNo, axis, 0, 0, 0);//设置报警使能，关闭报警
                                LTSMC.smc_write_sevon_pin(_ConnectNo, axis, 0);//打开伺服使能
                                LTSMC.smc_set_home_pin_logic(_ConnectNo, axis, 0, 0);//设置原点低电平有效
                                LTSMC.smc_set_home_profile_unit(_ConnectNo, axis, start, speed, acc, dec);//设置起始速度、运行速度、停止速度、加速时间、减速时间
                                LTSMC.smc_set_homemode(_ConnectNo, axis, 0, 1, 1, 0);//设置回零模式
                                LTSMC.smc_set_home_position_unit(_ConnectNo, axis, 0, offset);//设置偏移模式
                                LTSMC.smc_home_move(_ConnectNo, axis);//启动回零


                            }
                        } catch (Exception ex) {
                            return $"false|回原点失败：{ex.Message}";
                        }
                        return "true|"; // 添加返回语句
                        break;
                    case "Diandong":
                        try {
                            ushort axis = Convert.ToByte(parts[1]);
                            ushort dir = Convert.ToByte(parts[2]);
                            double start = 0;
                            double speed = GetAxisSpeed(axis);
                            double stop = 10;
                            double acc = 0.1;
                            double dec = 0.1;

                            // 轴参数配置
                            LTSMC.smc_set_equiv(_ConnectNo, axis, 1); // 设置脉冲当量
                            LTSMC.smc_set_alm_mode(_ConnectNo, axis, 0, 0, 0); // 关闭报警
                            LTSMC.smc_write_sevon_pin(_ConnectNo, axis, 0); // 打开伺服使能
                            LTSMC.smc_set_pulse_outmode(_ConnectNo, axis, 0); // 脉冲模式（脉冲+方向）
                            LTSMC.smc_set_s_profile(_ConnectNo, axis, 0, 0.01); // S段时间
                            LTSMC.smc_set_profile_unit(_ConnectNo, axis, start, speed, acc, dec, stop); // 运动参数
                            LTSMC.smc_set_dec_stop_time(_ConnectNo, axis, dec); // 减速停止时间
                            LTSMC.smc_vmove(_ConnectNo, axis, dir); // 连续运动（1=反转，0=正转）


                        } catch (Exception ex) {
                            return $"false|点动运动失败：{ex.Message}";
                        }
                        return "true|"; // 添加返回语句
                        break;
                    case "Stop":
                        try {
                            ushort axis = Convert.ToByte(parts[1]);
                            LTSMC.smc_stop(_ConnectNo, axis, 0); // 0=减速停止
                        } catch (Exception ex) {
                            return $"减速停止出错：{ex.Message}";
                        }
                        return "true|"; // 添加返回语句
                        break;
                    case "StopAll":
                        try {
                            for (int i = 0; i < 3; i++) {
                                ushort axis = Convert.ToByte(i);
                                LTSMC.smc_stop(_ConnectNo, axis, 0); // 0=减速停止
                            }

                        } catch (Exception ex) {
                            return $"立即停止出错：{ex.Message}";
                        }
                        return "true|"; // 添加返回语句
                        break;
                    case "Close":
                        try {
                            for (ushort i = 0; i < 3; i++) {
                                LTSMC.smc_stop(_ConnectNo, i, 1); // 立即停止所有轴
                            }
                            LTSMC.smc_board_close(_ConnectNo);
                        } catch (Exception ex) {
                            return $"关闭运动控制器出错：{ex.Message}";
                        }

                        break;
                    case "Speed":
                        try {
                            StringBuilder sb = new StringBuilder();
                            sb.AppendFormat("true|");
                            for (int i = 0; i < 3; i++) {
                                // 读取当前速度
                                double speed = 0.0;
                                LTSMC.smc_read_current_speed_unit(_ConnectNo, Convert.ToByte(i), ref speed);
                                sb.AppendFormat("{0:F2}|", speed);
                            }
                            for (int i = 0; i < 3; i++) {
                                // 读取各轴位置
                                double pos = 0;
                                LTSMC.smc_get_position_unit(_ConnectNo, Convert.ToByte(i), ref pos);
                                sb.AppendFormat("{0:F2}|", pos);
                            }
                            // 检查各轴运动状态
                            short xs = LTSMC.smc_check_done(_ConnectNo, 0);
                            short ys = LTSMC.smc_check_done(_ConnectNo, 1);
                            short zs = LTSMC.smc_check_done(_ConnectNo, 2);
                            sb.Append((xs == 1 && ys == 1 && zs == 1) ? "停止" : "运行");
                            return sb.ToString();
                        } catch (Exception ex) {
                            return $"false|获取坐标或速度出错：{ex.Message}";
                        }

                        break;
                    case "Move":
                        try {
                            double targetX = double.Parse(parts[1]);
                            double targetY = double.Parse(parts[2]);
                            double targetZ = double.Parse(parts[3]);

                            // 获取坐标系编号（固定使用坐标系0）
                            ushort crd = 0;

                            // 设置运动参数
                            double speedX = GetAxisSpeed(0); // X轴速度
                            double speedY = GetAxisSpeed(1); // Y轴速度
                            double speedZ = GetAxisSpeed(2); // Z轴速度
                            double acc = 0.1;
                            double dec = 0.1;

                            //设置各轴参数
                            for (ushort i = 0; i < 3; i++) {
                                LTSMC.smc_set_equiv(_ConnectNo, i, 1); // 设置脉冲当量
                                LTSMC.smc_set_alm_mode(_ConnectNo, i, 0, 0, 0); // 关闭报警
                                LTSMC.smc_write_sevon_pin(_ConnectNo, i, 0); // 打开伺服使能
                                LTSMC.smc_set_pulse_outmode(_ConnectNo, i, 0); // 脉冲模式（脉冲+方向）
                                LTSMC.smc_set_s_profile(_ConnectNo, i, 0, 0.01); // S段时间
                                LTSMC.smc_set_profile_unit(_ConnectNo, i, 0, GetAxisSpeed(i), acc, dec, 0); // 运动参数
                                LTSMC.smc_set_dec_stop_time(_ConnectNo, i, dec); // 减速停止时间
                                LTSMC.smc_pmove_unit(_ConnectNo, i, i == 0 ? targetX : i == 1 ? targetY : targetZ, 1);
                            }
                        } catch (Exception ex) {
                            return $"false|移动失败：{ex.Message}";
                        }
                        return "true|";
                        break;
                    case "ContiMove":
                        try {
                            // 解析轨迹点数据
                            string pointsData = parts[1];
                            string[] pointStrs = pointsData.Split(';');
                            List<(double X, double Y, double Z)> points = new List<(double, double, double)>();

                            foreach (string pointStr in pointStrs) {
                                if (!string.IsNullOrEmpty(pointStr)) {
                                    string[] coords = pointStr.Split(',');
                                    if (coords.Length == 3) {
                                        double x = double.Parse(coords[0]);
                                        double y = double.Parse(coords[1]);
                                        double z = double.Parse(coords[2]);
                                        points.Add((x, y, z));
                                    }
                                }
                            }
                            // ✅ 新增：配置插补坐标系的速度曲线（核心缺失）
                            ushort crd = 0;
                            double vecMinVel = 5;    // 插补最小速度
                            double vecMaxVel = 8000; // 插补最大速度（取X/Y轴中较小值）
                            double vecAcc = 0.1;     // 插补加速时间
                            double vecDec = 0.1;     // 插补减速时间
                            double vecStopVel = 5;   // 插补停止速度
                            LTSMC.smc_set_vector_profile_unit(_ConnectNo, crd, vecMinVel, vecMaxVel, vecAcc, vecDec, vecStopVel);

                            //设置各轴参数
                            for (ushort i = 0; i < 3; i++) {
                                LTSMC.smc_set_equiv(_ConnectNo, i, 1); // 设置脉冲当量
                                LTSMC.smc_set_alm_mode(_ConnectNo, i, 0, 0, 0); // 关闭报警
                                LTSMC.smc_write_sevon_pin(_ConnectNo, i, 0); // 打开伺服使能
                                LTSMC.smc_set_pulse_outmode(_ConnectNo, i, 0); // 脉冲模式（脉冲+方向）
                                LTSMC.smc_set_s_profile(_ConnectNo, i, 0, 0.01); // S段时间
                                                                                 // ✅ 修复：单轴速度参数和插补匹配
                                LTSMC.smc_set_profile_unit(_ConnectNo, i, vecMinVel, GetAxisSpeed(i), vecAcc, vecDec, vecStopVel);
                                LTSMC.smc_set_dec_stop_time(_ConnectNo, i, vecDec); // 减速停止时间
                            }

                            ushort[] axes = new ushort[] { 0, 1, 2 };
                            LTSMC.smc_conti_open_list(_ConnectNo, crd, 3, axes);

                            // ✅ 强制回零：先移动到X=0,Y=当前Y,Z=0（确保第一步回零）
                            double currentY = 0;
                            LTSMC.smc_get_position_unit(_ConnectNo, 1, ref currentY);
                            double[] homePos = new double[] { 0, currentY, 0 };
                            LTSMC.smc_conti_line_unit(_ConnectNo, crd, 3, axes, homePos, 1, 0);

                            // 批量加入轨迹点
                            foreach (var p in points) {
                                double[] pos = new double[] { p.X, p.Y, p.Z };
                                LTSMC.smc_conti_line_unit(_ConnectNo, crd, 3, axes, pos, 1, 0);
                            }

                            // 启动执行
                            LTSMC.smc_conti_start_list(_ConnectNo, crd);

                        } catch (Exception ex) {
                            return $"false|连续插补失败：{ex.Message}";
                        }
                        return "true|";
                        break;
                    case "TestLine":
                        try {
                            ushort crd = 0;
                            double vecMinVel = 50;       // 提升最小速度（避免启停卡顿）
                            double vecMaxVel = 8000;     // 插补最大速度（和单轴一致）
                            double vecAcc = 0.2;         // 降低加速时间（SMC600对加速更敏感）
                            double vecDec = 0.2;
                            double vecStopVel = 50;

                            // ========== 第一步：单轴初始化（复用TestSingle的成功配置） ==========
                            bool axisInitSuccess = true;
                            for (ushort i = 0; i < 3; i++) {
                                // 完全复用单轴测试的成功配置
                                LTSMC.smc_set_equiv(_ConnectNo, i, 1);
                                LTSMC.smc_set_alm_mode(_ConnectNo, i, 0, 0, 0);
                                LTSMC.smc_write_sevon_pin(_ConnectNo, i, 0); // 你的使能逻辑
                                LTSMC.smc_set_pulse_outmode(_ConnectNo, i, 0);
                                LTSMC.smc_set_s_profile(_ConnectNo, i, 0, 0.01);
                                LTSMC.smc_set_profile_unit(_ConnectNo, i, vecMinVel, GetAxisSpeed(i), vecAcc, vecDec, vecStopVel);
                                LTSMC.smc_set_dec_stop_time(_ConnectNo, i, vecDec);
                                LTSMC.smc_clear_stop_reason(_ConnectNo, i);

                                // 验证轴初始化是否成功
                                short axisState = LTSMC.smc_check_axis_state(_ConnectNo, i);
                                if (axisState != 0) { // 0=正常，非0=异常（手册3.6节）
                                    axisInitSuccess = false;
                                    return $"false|轴{i}初始化异常，状态码={axisState}";
                                }
                            }
                            if (!axisInitSuccess) return "false|轴初始化失败";

                            // ========== 第二步：插补坐标系重置+参数配置（关键修复） ==========
                            // 强制停止并清空插补缓冲区（SMC600需要显式清空）
                            LTSMC.smc_conti_stop_list(_ConnectNo, crd, 1); // 1=立即停止
                            LTSMC.smc_conti_close_list(_ConnectNo, crd);
                            Thread.Sleep(500); // 等待缓冲区清空

                            // 重新配置插补坐标系（必须在打开缓冲区前）
                            LTSMC.smc_set_vector_profile_unit(_ConnectNo, crd, vecMinVel, vecMaxVel, vecAcc, vecDec, vecStopVel);
                            LTSMC.smc_set_vector_s_profile(_ConnectNo, crd, 0, 0.01);
                            // 新增：强制插补坐标系绑定轴（SMC600容易忽略）
                            ushort[] bindAxes = new ushort[] { 0, 1, 2 };
                            LTSMC.smc_set_crd_axes(_ConnectNo, crd, 3, bindAxes); // 手册2.2.4.1节

                            // ========== 第三步：分步加载轨迹点（验证每一步） ==========
                            // 打开缓冲区
                            int openRet = LTSMC.smc_conti_open_list(_ConnectNo, crd, 3, bindAxes);
                            if (openRet != 0) { // 0=成功，非0=失败（手册3.11节）
                                return $"false|打开插补缓冲区失败，错误码={openRet}";
                            }

                            // 加载第一个点（当前位置→作为插补起点，避免跳变）
                            double currentX = 0, currentY = 0, currentZ = 0;
                            LTSMC.smc_get_position_unit(_ConnectNo, 0, ref currentX);
                            LTSMC.smc_get_position_unit(_ConnectNo, 1, ref currentY);
                            LTSMC.smc_get_position_unit(_ConnectNo, 2, ref currentZ);
                            double[] startPos = new double[] { currentX, currentY, currentZ };
                            int loadRet1 = LTSMC.smc_conti_line_unit(_ConnectNo, crd, 3, bindAxes, startPos, 1, 0);
                            if (loadRet1 != 0) {
                                return $"false|加载起点失败，错误码={loadRet1}";
                            }

                            // 加载目标点1
                            double[] pos1 = new double[] { 10000, 10000, -20000 };
                            int loadRet2 = LTSMC.smc_conti_line_unit(_ConnectNo, crd, 3, bindAxes, pos1, 1, 0);
                            if (loadRet2 != 0) {
                                return $"false|加载目标点1失败，错误码={loadRet2}";
                            }

                            // 加载目标点2
                            double[] pos2 = new double[] { 20000, 20000, -20000 };
                            int loadRet3 = LTSMC.smc_conti_line_unit(_ConnectNo, crd, 3, bindAxes, pos2, 1, 0);
                            if (loadRet3 != 0) {
                                return $"false|加载目标点2失败，错误码={loadRet3}";
                            }

                            // ========== 第四步：启动插补+验证状态 ==========
                            int startRet = LTSMC.smc_conti_start_list(_ConnectNo, crd);
                            if (startRet != 0) {
                                return $"false|启动插补失败，错误码={startRet}";
                            }

                            // 等待插补启动（500ms）
                            Thread.Sleep(500);
                            short runState = LTSMC.smc_conti_get_run_state(_ConnectNo, crd);
                            // runState：0=运行，1=暂停，2=正常停止，3=未启动，4=空闲

                            return $"true|插补启动成功！插补状态={runState}，起点({currentX:F2},{currentY:F2},{currentZ:F2}) → (10000,10000,-20000) → (20000,20000,-20000)";
                        } catch (Exception ex) {
                            return $"false|调试直线插补失败：{ex.Message}";
                        }
                        break;
                    case "TestSingle":
                        try {
                            ushort axis = 0; // 先测X轴
                            double target = 10000;
                            ushort mode = 1; // 绝对位置

                            // 单轴参数
                            LTSMC.smc_set_equiv(_ConnectNo, axis, 1);
                            LTSMC.smc_set_alm_mode(_ConnectNo, axis, 0, 0, 0);
                            LTSMC.smc_write_sevon_pin(_ConnectNo, axis, 0); // 你的使能逻辑
                            LTSMC.smc_set_pulse_outmode(_ConnectNo, axis, 0);
                            LTSMC.smc_set_profile_unit(_ConnectNo, axis, 5, 8000, 0.1, 0.1, 5);

                            // 单轴绝对移动
                            LTSMC.smc_pmove_unit(_ConnectNo, axis, target, mode);

                            // 等待完成
                            Thread.Sleep(3000);
                            double pos = 0;
                            LTSMC.smc_get_position_unit(_ConnectNo, axis, ref pos);

                            return $"true|X轴单轴测试：目标={target}，实际={pos:F2}";
                        } catch (Exception ex) {
                            return $"false|单轴测试失败：{ex.Message}";
                        }
                        break;
                }
                //switch (parts[0]) {
                //    case "MoveX": // 轴0点位运动
                //        int pos = int.Parse(parts[1]);
                //        int speed = int.Parse(parts[2]);
                //        laisaiSDK.DMC_SetSpeed(0, speed);
                //        laisaiSDK.DMC_Move(0, pos);
                //        return $"轴0已移动到{pos}，速度{speed}";

                //    case "GetPos": // 获取轴0当前位置
                //        int currentPos = laisaiSDK.DMC_GetPos(0);
                //        return currentPos.ToString();

                //    case "ArcMove": // 圆弧插补（示例）
                //        int xEnd = int.Parse(parts[1]);
                //        int yEnd = int.Parse(parts[2]);
                //        int i = int.Parse(parts[3]);
                //        int j = int.Parse(parts[4]);
                //        laisaiSDK.DMC_ArcMove(0, xEnd, yEnd, i, j, 50);
                //        return $"圆弧插补完成：终点({xEnd},{yEnd})，圆心偏移({i},{j})";

                //    case "Stop": // 停止所有轴
                //        laisaiSDK.DMC_StopAll();
                //        return "所有轴已停止";

                //    default:
                //        return "未知指令";
                //}

            } catch (Exception ex) {
                return $"false|执行失败：{ex.Message}";
            }
            return "true|";
        }
    }
}
