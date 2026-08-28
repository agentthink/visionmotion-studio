using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Leadshine;

namespace WindowsFormsApp.Helper {
    public class LaisaiMotionController {
        private ushort _ConnectNo = 0; // 连接编号
        private short ret = 0;
        private readonly string _ethIp = "192.168.2.11"; // SMC606的IP地址
        private readonly uint _ethPort = 8000; // 雷赛以太网默认端口
        
        private bool _isInitialized = false;
        
        // 获取指定轴的速度
        private double GetAxisSpeed(ushort axis) {
            if (axis == 0) {
                return 20000; // X轴速度
            } else if (axis == 1) {
                return 8500; // Y轴速度
            } else {
                return 20000; // Z轴速度
            }
        }
        
        // 初始化控制器
        public string Initialize() {
            try {
                // 打开控制器
                ret = LTSMC.smc_board_init_ex(_ConnectNo, 2, _ethIp, _ethPort, 8, 0, 1);
                if (ret != 0) {
                    return $"false|控制器打开失败，错误码：{ret}";
                }
                
                // 初始化完成
                _isInitialized = true;
                return "true|控制器初始化成功";
            } catch (Exception ex) {
                return $"false|初始化失败：{ex.Message}";
            }
        }
        
        // 关闭控制器
        public void Close() {
            if (_isInitialized) {
                LTSMC.smc_board_close(_ConnectNo);
                _isInitialized = false;
            }
        }
        
        // 点动控制
        public string MoveAxis(ushort axis, double targetPos) {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                double speed = GetAxisSpeed(axis);
                double acc = 0.1;
                double dec = 0.1;
                
                LTSMC.smc_set_equiv(_ConnectNo, axis, 1);
                LTSMC.smc_set_alm_mode(_ConnectNo, axis, 0, 0, 0);
                LTSMC.smc_write_sevon_pin(_ConnectNo, axis, 0);
                LTSMC.smc_set_pulse_outmode(_ConnectNo, axis, 0);
                LTSMC.smc_set_s_profile(_ConnectNo, axis, 0, 0.01);
                LTSMC.smc_set_profile_unit(_ConnectNo, axis, 0, speed, acc, dec, 0);
                LTSMC.smc_set_dec_stop_time(_ConnectNo, axis, dec);
                LTSMC.smc_pmove_unit(_ConnectNo, axis, targetPos, 1);
                
                return "true|";
            } catch (Exception ex) {
                return $"false|移动失败：{ex.Message}";
            }
        }
        
        // 停止指定轴
        public string StopAxis(ushort axis) {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                LTSMC.smc_stop(_ConnectNo, axis, 0);
                return "true|";
            } catch (Exception ex) {
                return $"false|停止失败：{ex.Message}";
            }
        }
        
        // 获取速度和位置
        public string GetSpeedAndPosition() {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                StringBuilder sb = new StringBuilder();
                sb.AppendFormat("true|");
                
                // 暂时跳过获取速度，避免访问冲突异常
                for (int i = 0; i < 3; i++) {
                    sb.AppendFormat("0.00|");
                }
                
                for (int i = 0; i < 3; i++) {
                    double pos = 0;
                    try {
                        LTSMC.smc_get_position_unit(_ConnectNo, Convert.ToByte(i), ref pos);
                    } catch {}
                    sb.AppendFormat("{0:F2}|", pos);
                }
                
                // 暂时跳过获取运动状态，避免访问冲突异常
                sb.Append("停止");
                
                return sb.ToString();
            } catch (Exception ex) {
                return $"false|获取坐标或速度出错：{ex.Message}";
            }
        }
        
        // 移动到指定位置
        public string Move(double targetX, double targetY, double targetZ) {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                ushort crd = 0;
                double vecMinVel = 0;
                double vecMaxVel = 8600;
                double vecAcc = 0.1;
                double vecDec = 0.1;
                double vecStopVel = 0;
                
                // 设置矢量运动参数
                LTSMC.smc_set_vector_profile_unit(_ConnectNo, crd, vecMinVel, vecMaxVel, vecAcc, vecDec, vecStopVel);
                
                // 设置各轴参数
                for (ushort i = 0; i < 3; i++) {
                    LTSMC.smc_set_equiv(_ConnectNo, i, 1);
                    LTSMC.smc_set_alm_mode(_ConnectNo, i, 0, 0, 0);
                    LTSMC.smc_write_sevon_pin(_ConnectNo, i, 0);
                    LTSMC.smc_set_pulse_outmode(_ConnectNo, i, 0);
                    LTSMC.smc_set_s_profile(_ConnectNo, i, 0, 0.01);
                    LTSMC.smc_set_profile_unit(_ConnectNo, i, vecMinVel, GetAxisSpeed(i), vecAcc, vecDec, vecStopVel);
                    LTSMC.smc_set_dec_stop_time(_ConnectNo, i, vecDec);
                }
                // 使用直线插补运动到目标位置
                ushort[] axes = new ushort[] { 0, 1, 2 };
                double[] pos = new double[] { targetX, targetY, targetZ };
                LTSMC.smc_line_unit(_ConnectNo, crd, 3, axes, pos, 1);
                
                return "true|";
            } catch (Exception ex) {
                return $"false|移动失败：{ex.Message}";
            }
        }
        
        // 连续插补运动
        public string ContiMove(string pointsData,ushort pisMode = 1) {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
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
                
                ushort crd = 0;
                double vecMinVel = 8600;
                double vecMaxVel = 8600;
                double vecAcc = 0.1;
                double vecDec = 0.1;
                double vecStopVel = 100;
                
                LTSMC.smc_set_vector_profile_unit(_ConnectNo, crd, vecMinVel, vecMaxVel, vecAcc, vecDec, vecStopVel);

                for (ushort i = 0; i < 3; i++) {
                    LTSMC.smc_set_equiv(_ConnectNo, i, 1);
                    LTSMC.smc_set_alm_mode(_ConnectNo, i, 0, 0, 0);
                    LTSMC.smc_write_sevon_pin(_ConnectNo, i, 0);
                    LTSMC.smc_set_pulse_outmode(_ConnectNo, i, 0);
                    LTSMC.smc_set_s_profile(_ConnectNo, i, 0, 0.01);
                    LTSMC.smc_set_profile_unit(_ConnectNo, i, vecMinVel, GetAxisSpeed(i), vecAcc, vecDec, vecStopVel);
                    LTSMC.smc_set_dec_stop_time(_ConnectNo, i, vecDec);
                }

                ushort[] axes = new ushort[] { 0, 1, 2 };
                LTSMC.smc_conti_stop_list(_ConnectNo, crd, 0);
                LTSMC.smc_conti_close_list(_ConnectNo, crd);
                LTSMC.smc_conti_open_list(_ConnectNo, crd, 3, axes);
                
                // 先回到X和Z轴的0坐标位置
                //double currentY = 0;
                //try {
                //    LTSMC.smc_get_position_unit(_ConnectNo, 1, ref currentY);
                //} catch {}
                //double[] homePos = new double[] { 0, currentY, 0 };
                //LTSMC.smc_conti_line_unit(_ConnectNo, crd, 3, axes, homePos, 1, 0);
                
                // 批量加入轨迹点
                foreach (var p in points) {
                    double[] pos = new double[] { p.X, p.Y, p.Z };
                    LTSMC.smc_conti_line_unit(_ConnectNo, crd, 3, axes, pos, pisMode, 0);
                }
                
              var result =  LTSMC.smc_conti_start_list(_ConnectNo, crd);
                return "true|连续插补运动已启动";
            } catch (Exception ex) {
                return $"false|连续插补失败：{ex.Message}";
            }
        }
        
        // 调试直线插补
        public string TestLine() {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                ushort crd = 0;
                double vecMinVel = 5;
                double vecMaxVel = 8000;
                double vecAcc = 0.1;
                double vecDec = 0.1;
                double vecStopVel = 5;
                
                double currentX = 0, currentY = 0, currentZ = 0;
                LTSMC.smc_get_position_unit(_ConnectNo, 0, ref currentX);
                LTSMC.smc_get_position_unit(_ConnectNo, 1, ref currentY);
                LTSMC.smc_get_position_unit(_ConnectNo, 2, ref currentZ);
                
                LTSMC.smc_conti_stop_list(_ConnectNo, crd, 0);
                LTSMC.smc_conti_close_list(_ConnectNo, crd);
                
                LTSMC.smc_set_vector_profile_unit(_ConnectNo, crd, vecMinVel, vecMaxVel, vecAcc, vecDec, vecStopVel);
                
                for (ushort i = 0; i < 3; i++) {
                    LTSMC.smc_set_equiv(_ConnectNo, i, 1);
                    LTSMC.smc_set_alm_mode(_ConnectNo, i, 0, 0, 0);
                    LTSMC.smc_write_sevon_pin(_ConnectNo, i, 0);
                    LTSMC.smc_set_pulse_outmode(_ConnectNo, i, 0);
                    LTSMC.smc_set_s_profile(_ConnectNo, i, 0, 0.01);
                    LTSMC.smc_set_profile_unit(_ConnectNo, i, vecMinVel, GetAxisSpeed(i), vecAcc, vecDec, vecStopVel);
                    LTSMC.smc_set_dec_stop_time(_ConnectNo, i, vecDec);
                }
                
                ushort[] axes = new ushort[] { 0, 1, 2 };
                LTSMC.smc_conti_open_list(_ConnectNo, crd, 3, axes);
                
                double[] pos1 = new double[] { 10000, 10000, -20000 };
                LTSMC.smc_conti_line_unit(_ConnectNo, crd, 3, axes, pos1, 1, 0);
                
                double[] pos2 = new double[] { 20000, 20000, -20000 };
                LTSMC.smc_conti_line_unit(_ConnectNo, crd, 3, axes, pos2, 1, 0);
                
                LTSMC.smc_conti_start_list(_ConnectNo, crd);
                
                return $"true|调试直线插补已启动：当前位置({currentX:F2},{currentY:F2},{currentZ:F2}) -> (10000,10000,-20000) -> (20000,20000,-20000)";
            } catch (Exception ex) {
                return $"false|调试直线插补失败：{ex.Message}";
            }
        }
        
        // 点动控制
        public string Diandong(ushort axis, int direction) {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                double speed = GetAxisSpeed(axis);
                double acc = 0.1;
                double dec = 0.1;
                
                LTSMC.smc_set_equiv(_ConnectNo, axis, 1);
                LTSMC.smc_set_alm_mode(_ConnectNo, axis, 0, 0, 0);
                LTSMC.smc_write_sevon_pin(_ConnectNo, axis, 0);
                LTSMC.smc_set_pulse_outmode(_ConnectNo, axis, 0);
                LTSMC.smc_set_s_profile(_ConnectNo, axis, 0, 0.01);
                LTSMC.smc_set_profile_unit(_ConnectNo, axis, 0, speed, acc, dec, 0);
                LTSMC.smc_set_dec_stop_time(_ConnectNo, axis, dec);
                
                // 点动方向：1为正方向，0为负方向
                double targetPos = direction == 1 ? 100000 : -100000;
                LTSMC.smc_pmove_unit(_ConnectNo, axis, targetPos, 1);
                
                return "true|";
            } catch (Exception ex) {
                return $"false|点动失败：{ex.Message}";
            }
        }
        
        // 停止指定轴
        public string Stop(ushort axis) {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                LTSMC.smc_stop(_ConnectNo, axis, 0);
                return "true|";
            } catch (Exception ex) {
                return $"false|停止失败：{ex.Message}";
            }
        }
        
        // 停止所有轴
        public string StopAll() {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                for (ushort i = 0; i < 3; i++) {
                    LTSMC.smc_stop(_ConnectNo, i, 0);
                }
                LTSMC.smc_conti_stop_list(_ConnectNo, 0, 0);
                LTSMC.smc_conti_close_list(_ConnectNo, 0);
                return "true|";
            } catch (Exception ex) {
                return $"false|停止所有轴失败：{ex.Message}";
            }
        }
        
        // 回原点
        public string Huiyuandian() {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                for (ushort i = 0; i < 3; i++) {
                    ushort axis = i;
                    ushort dir = i;
                    double start = 0;
                    double speed = GetAxisSpeed(axis);
                    double stop = 10;
                    double acc = 0.1;
                    double dec = 0.1;
                    double offset = 0;
                    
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
                
                return "true|";
            } catch (Exception ex) {
                return $"false|回原点失败：{ex.Message}";
            }
        }
        
        // 回安全位
        public string HuiAnquanwei() {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                // 先停止并关闭连续插补列表，避免影响单轴运动
                ushort crd = 0;
                LTSMC.smc_conti_stop_list(_ConnectNo, crd, 0);
                LTSMC.smc_conti_close_list(_ConnectNo, crd);
                
                // 停止所有轴的运动
                for (ushort i = 0; i < 3; i++) {
                    LTSMC.smc_stop(_ConnectNo, i, 0);
                }
                
                for (ushort i = 0; i < 3; i++) {
                    ushort axis = i;
                    ushort dir = i;
                    double start = 0;
                    double speed = GetAxisSpeed(axis);
                    double stop = 10;
                    double acc = 0.1;
                    double dec = 0.1;
                    double offset = 0;

                    LTSMC.smc_set_pulse_outmode(_ConnectNo, axis, 0);//设置脉冲模式
                    LTSMC.smc_set_equiv(_ConnectNo, axis, 1);//设置脉冲当量
                    LTSMC.smc_set_alm_mode(_ConnectNo, axis, 0, 0, 0);//设置报警使能，关闭报警
                    LTSMC.smc_write_sevon_pin(_ConnectNo, axis, 0);//打开伺服使能
                    LTSMC.smc_set_home_pin_logic(_ConnectNo, axis, 0, 0);//设置原点低电平有效
                    LTSMC.smc_set_home_profile_unit(_ConnectNo, axis, start, speed, acc, dec);//设置起始速度、运行速度、停止速度、加速时间、减速时间
                    LTSMC.smc_set_homemode(_ConnectNo, axis, 0, 1, 1, 0);//设置回零模式
                    LTSMC.smc_set_home_position_unit(_ConnectNo, axis, 0, offset);//设置偏移模式
                    LTSMC.smc_pmove_unit(_ConnectNo, axis, axis == 0 ? -64000 : axis == 1 ? -60000 : 0, 1);
                }

                return "true|";
            } catch (Exception ex) {
                return $"false|回安全位失败：{ex.Message}";
            }
        }
        
        // 位置置零
        public string Zhiling() {
            try {
                if (!_isInitialized) {
                    return "false|控制器未初始化";
                }
                
                for (ushort i = 0; i < 3; i++) {
                    LTSMC.smc_set_position_unit(_ConnectNo, i, 0);//位置清零
                }
                
                return "true|";
            } catch (Exception ex) {
                return $"false|位置置零失败：{ex.Message}";
            }
        }
    }
}