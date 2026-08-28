using MvCameraControl;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WindowsFormsApp.Helper;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;
using Button = System.Windows.Forms.Button;
namespace WindowsFormsApp {
    public partial class MainForm : Form {
        // 设备相机列表和当前设备
        private List<IDeviceInfo> devInfoList = new List<IDeviceInfo>();
        private IDevice camera = null;

        // 采集标志和接收线程
        private bool isGrabbing = false;
        private Thread receiveThread = null;

        // 设备类型（支持GigE）
        private readonly DeviceTLayerType enumTLayerType = DeviceTLayerType.MvGigEDevice;

        // 采集张数计数器
        private int frameCount = 0;
        // 上一次更新时间
        private DateTime lastUpdateTime;
        // 带宽速率（Mbps）
        private double bandwidthRate = 0;

        private System.Windows.Forms.Timer updateTimer;

        // 主进程WinForm中定义辅助进程变量
        private System.Diagnostics.Process motionProcess;

        private List<Point2f> lineStartPoints = new List<Point2f>();
        private List<Point2f> lineEndPoints = new List<Point2f>();
        private List<Point2f> trajectoryPoints = new List<Point2f>();
        private List<double> Mark1Points = new List<double>();
        private List<double> Mark2Points = new List<double>();
        private double imgMark1X = 0;
        private double imgMark1Y = 0;
        private double imgMark2X = 0;
        private double imgMark2Y = 0;

        // 添加标定辅助类实例
        private CalibrationHelper calibrationHelper = new CalibrationHelper();

        // 添加运动控制器实例
        private LaisaiMotionController motionController = new LaisaiMotionController();

        // 添加多边形处理器实例
        private PolygonProcessor polygonProcessor = new PolygonProcessor();
        // 存储多边形顶点坐标
        private List<List<Point2f>> polygonPoints = new List<List<Point2f>>();


        private TextToTrajectory _trajectoryGenerator;
        private List<TextToTrajectory.Point3D> _currentTrajectory; // 存储当前生成的轨迹

        private int _currentPointIndex = 0;
        private List<TextToTrajectory.Point3D> _trajectoryForAnimation;
        private Bitmap _baseBitmap; // 保存原始背景图

        private const double PULSES_PER_MM = 1600.0;

        public MainForm() {
            InitializeComponent();

            // 初始化海康SDK
            SDKSystem.Initialize();
            // 允许跨线程访问控件
            Control.CheckForIllegalCrossThreadCalls = false;

            picDisplay.SizeMode = PictureBoxSizeMode.Zoom; // 保持比例缩放
            picDisplay.SizeMode = PictureBoxSizeMode.Normal; // 原始大小
            // 初始按钮状态
            btn_StartGrabbing.Enabled = false;
            btn_StopGrabbing.Enabled = false;

            // 枚举相机
            EnumCamera();

            updateTimer = new System.Windows.Forms.Timer();
            updateTimer.Interval = 1000; // 1秒更新一次
            updateTimer.Tick += UpdateTimer_Tick;



            _trajectoryGenerator = new TextToTrajectory();
            _currentTrajectory = new List<TextToTrajectory.Point3D>();

            // 每 50ms 画一个点，可调整速度
            timer2.Tick += AnimationTimer_Tick;
        }

        private void InitSmc() {
            string result = motionController.Initialize();
            string[] resStr = result.Split('|');
            if (resStr[0] == "false") {
                if (resStr.Length > 1 && !string.IsNullOrEmpty(resStr[1])) {
                    MessageBox.Show(resStr[1]);
                }
                this.button1.Enabled = false;
                this.button2.Enabled = false;
                this.button3.Enabled = false;
                this.button4.Enabled = false;
                this.button5.Enabled = false;
                this.button6.Enabled = false;
                this.button7.Enabled = false;
                this.button8.Enabled = false;
                this.button9.Enabled = false;
            } else {
                this.label25.Text = "已连接";
                this.button1.Enabled = true;
                this.button2.Enabled = true;
                this.button3.Enabled = true;
                this.button4.Enabled = true;
                this.button5.Enabled = true;
                this.button6.Enabled = true;
                this.button7.Enabled = true;
                this.button8.Enabled = true;
                this.button9.Enabled = true;
                // 不要关闭控制器，保持连接状态
                timer1.Start();
            }
        }
        private void ControlBtnMouseDown(object sender, MouseEventArgs e) {
            Button btn = sender as Button;
            string tag = btn.Tag.ToString();
            string[] cmd = tag.Split('-');
            int axios = cmd[0] == "x" ? 0 : cmd[0] == "y" ? 1 : 2;
            int dir = cmd[1] == "正" ? 1 : 0;
            try {
                string result = motionController.Diandong((ushort)axios, dir);
                string[] resStr = result.Split('|');
                if (resStr[0] == "false") {
                    MessageBox.Show(resStr[1]);
                } else {
                }
            } catch (Exception ex) {
                MessageBox.Show(ex.Message);
            }
        }
        private void ControlBtnMouseUp(object sender, MouseEventArgs e) {
            Button btn = sender as Button;
            string tag = btn.Tag.ToString();
            string[] cmd = tag.Split('-');
            int axios = cmd[0] == "x" ? 0 : cmd[0] == "y" ? 1 : 2;
            try {
                string result = motionController.Stop((ushort)axios);
                string[] resStr = result.Split('|');
                if (resStr[0] == "false") {
                    if (resStr.Length > 1 && !string.IsNullOrEmpty(resStr[1])) {
                        MessageBox.Show(resStr[1]);
                    }
                }
            } catch (Exception ex) {
                MessageBox.Show(ex.Message);
            }
        }
        private void UpdateTimer_Tick(object sender, EventArgs e) {
            // 计算帧率
            TimeSpan elapsed = DateTime.Now - lastUpdateTime;
            double fps = frameCount / elapsed.TotalSeconds;

            // 计算带宽
            if (camera != null && camera is IGigEDevice) {
                // 获取包大小
                IIntValue intValue;
                int result = camera.Parameters.GetIntValue("GevSCPSPacketSize", out intValue);
                if (result == MvError.MV_OK) {
                    int packetSize = (int)intValue.CurValue;

                    // 获取图像大小
                    result = camera.Parameters.GetIntValue("Width", out intValue);
                    int width = (int)intValue.CurValue;

                    result = camera.Parameters.GetIntValue("Height", out intValue);
                    int height = (int)intValue.CurValue;

                    // 获取像素格式
                    IEnumValue enumValue;
                    result = camera.Parameters.GetEnumValue("PixelFormat", out enumValue);
                    MvGvspPixelType pixelType = (MvGvspPixelType)enumValue.CurEnumEntry.Value;

                    // 计算每个像素的字节数
                    int bytesPerPixel = GetBytesPerPixel(pixelType);

                    // 计算每帧大小（字节）
                    int frameSize = width * height * bytesPerPixel;

                    // 计算带宽（Mbps）
                    bandwidthRate = (frameSize * fps * 8) / (1024 * 1024);
                }
            }
            // 更新UI显示
            //label14.Text = $"采集张数: {frameCount}";
            label8.Text = $"{fps:F2} FPS";
            label13.Text = $"{bandwidthRate:F2} Mbps";

            // 重置计数器和时间
            frameCount = 0;
            lastUpdateTime = DateTime.Now;
        }
        // 获取像素格式对应的字节数
        private int GetBytesPerPixel(MvGvspPixelType pixelType) {
            switch (pixelType) {
                case MvGvspPixelType.PixelType_Gvsp_Mono8:
                    return 1;
                case MvGvspPixelType.PixelType_Gvsp_RGB8_Packed:
                case MvGvspPixelType.PixelType_Gvsp_BGR8_Packed:
                    return 3;
                case MvGvspPixelType.PixelType_Gvsp_RGBA8_Packed:
                case MvGvspPixelType.PixelType_Gvsp_BGRA8_Packed:
                    return 4;
                default:
                    return 1;
            }
        }

        /// <summary>
        /// 查找相机
        /// </summary>
        private void EnumCamera() {
            devInfoList.Clear();
            int ret = DeviceEnumerator.EnumDevices(enumTLayerType, out devInfoList);

            if (ret != MvError.MV_OK) {
                MessageBox.Show($"枚举失败，错误码：{ret:X8}");
                return;
            }

            if (devInfoList == null || devInfoList.Count == 0) {
                MessageBox.Show("未找到相机，请确认网卡IP在192.168.2.x网段");
                btn_StartGrabbing.Enabled = false;
                return;
            }

            var dev = devInfoList[0];
            this.label5.Text = dev.ManufacturerName;
            this.label6.Text = dev.SerialNumber;
            this.label7.Text = dev.ModelName;
            btn_StartGrabbing.Enabled = true;
            btn_StopGrabbing.Enabled = false;
        }

        private async Task OpenCamera() {
            if (devInfoList.Count == 0) {
                MessageBox.Show("请先查找相机！");
                return;
            }
            if (isGrabbing) {
                MessageBox.Show("正在采集中，请勿重复启动！");
                return;
            }

            try {
                // 若相机已存在，先关闭旧实例
                if (camera != null && camera.IsConnected) {
                    camera.Close();
                    camera.Dispose();
                }

                // 创建设备并打开
                camera = DeviceFactory.CreateDevice(devInfoList[0]);
                int result = camera.Open();
                if (result != MvError.MV_OK) {
                    MessageBox.Show("打开设备失败！");
                    return;
                }

                // GigE设备优化包大小
                if (camera is IGigEDevice gigEDevice) {
                    if (gigEDevice.GetOptimalPacketSize(out int packetSize) == MvError.MV_OK) {
                        camera.Parameters.SetIntValue("GevSCPSPacketSize", packetSize);
                    }
                }

                // 设置连续采集、关闭触发
                camera.Parameters.SetEnumValueByString("AcquisitionMode", "Continuous");
                camera.Parameters.SetEnumValueByString("TriggerMode", "Off");

                // 启动采集线程
                isGrabbing = true;
                receiveThread = new Thread(ReceiveThreadProcess) { IsBackground = true };
                receiveThread.Start();

                // 开始流采集
                if (camera.StreamGrabber.StartGrabbing() != MvError.MV_OK) {
                    isGrabbing = false;
                    MessageBox.Show("开始采集失败！");
                    return;
                }

                // 更新按钮状态
                btn_StartGrabbing.Enabled = false;
                btn_StopGrabbing.Enabled = true;
                //MessageBox.Show("开始采集成功！");
                updateTimer.Start();
                this.label12.Text = "采集中";
                // 初始化计数器和时间
                frameCount = 0;
                lastUpdateTime = DateTime.Now;
            } catch (Exception ex) {
                MessageBox.Show("打开相机异常：" + ex.Message);
            }
        }

        private void ReceiveThreadProcess() {
            ImageProcessor processor = new ImageProcessor(); // 实例化处理类
            int frameSkip = 0; // 用于控制帧率
            int skipFrames = 10; // 每10帧处理一次，减少处理频率

            while (isGrabbing) {
                IFrameOut frameOut;
                // 1. 从相机缓存区取出一帧
                int nRet = camera.StreamGrabber.GetImageBuffer(1000, out frameOut);

                if (MvError.MV_OK == nRet) {
                    frameCount++;
                    frameSkip++;

                    // 只处理指定间隔的帧，减少处理频率
                    if (frameSkip % skipFrames == 0) {
                        // 使用Task.Run处理图像处理，避免阻塞主线程
                        Task.Run(() => {
                            try {
                                // 2. 将海康的图像数据转换为Bitmap，再转换为Mat
                                using (Bitmap bmp = frameOut.Image.ToBitmap()) {
                                    Mat rawMat = BitmapConverter.ToMat(bmp);

                                    // 3. 调用识别算法
                                    //var result1 = processor.ProcessTrack(rawMat);
                                    var result = polygonProcessor.ProcessPolygon(rawMat);

                                    if (result != null && result.VisualImage != null) {
                                        // 4. 跨线程更新 UI 显示
                                        this.BeginInvoke(new Action(() => {
                                            // 释放掉上一帧的图片，防止内存溢出
                                            if (picDisplay.Image != null) picDisplay.Image.Dispose();

                                            // 调整图像大小以适应PictureBox
                                            picDisplay.SizeMode = PictureBoxSizeMode.Zoom;
                                            picDisplay.Image = result.VisualImage;
                                        }));
                                        //this.lineStartPoints = result.lineStartPoints;
                                        //this.lineEndPoints = result.lineEndPoints;
                                        this.trajectoryPoints = result.TrajectoryPoints;
                                    }

                                    // 处理多边形（使用上面已经处理过的结果）
                                    if (result != null && result.PolygonPoints != null) {
                                        this.polygonPoints = result.PolygonPoints;
                                    }

                                    // 释放Mat资源
                                    rawMat.Dispose();
                                }
                            } catch (Exception ex) {
                                // 捕获并记录错误
                                Console.WriteLine("OpenCV处理错误: " + ex.Message);
                            }
                        });
                    }

                    // 5. 必须释放海康的缓冲区，否则相机很快就会停止发图
                    camera.StreamGrabber.FreeImageBuffer(frameOut);
                }
            }
        }

        /// <summary>
        /// 停止采集
        /// </summary>
        private async Task StopGrab() {
            if (!isGrabbing) {
                return;
            }

            isGrabbing = false;

            // 等待线程结束
            if (receiveThread != null) {
                receiveThread.Join(1000);
                receiveThread = null;
            }

            // 停止流采集
            if (camera != null && camera.IsConnected) {
                camera.StreamGrabber.StopGrabbing();
            }

            // 清空Panel显示
            //panel1.Invalidate();

            // 更新按钮状态
            btn_StartGrabbing.Enabled = true;
            btn_StopGrabbing.Enabled = false;
            //MessageBox.Show("已停止采集！");
            this.label12.Text = "停止采集";
            label8.Text = "-";
            label13.Text = "-";
            // 停止定时器
            updateTimer.Stop();
        }

        private void btn_ConnectCamera_Click(object sender, EventArgs e) {
            EnumCamera();
        }

        private void btn_StartGrabbing_Click(object sender, EventArgs e) {
            OpenCamera();
        }

        private void btn_StopGrabbing_Click(object sender, EventArgs e) {
            StopGrab();
        }

        /// <summary>
        /// 窗体关闭时释放所有资源
        /// </summary>
        private void MainForm_FormClosing(object sender, FormClosingEventArgs e) {
            timer1.Stop();
            timer2.Stop();
            StopGrab();
            camera?.Close();
            camera?.Dispose();
            SDKSystem.Finalize();
        }

        private void MainForm_Load(object sender, EventArgs e) {
            // 初始化运动控制器
            InitSmc();
        }

        private void timer1_Tick(object sender, EventArgs e) {
            if (this.label25.Text != "已连接") return;
            string result = motionController.GetSpeedAndPosition();
            string[] resStr = result.Split('|');
            if (resStr[0] == "false") {
                if (resStr.Length > 1 && (resStr[1] != "" || resStr[1] != null)) {
                    MessageBox.Show(resStr[1]);
                }
            } else {
                // 只在有有效数据时更新UI
                if (resStr.Length >= 8) {
                    this.label16.Text = resStr[1];
                    this.label15.Text = resStr[2];
                    this.label14.Text = resStr[3];
                    this.label22.Text = resStr[4];
                    this.label23.Text = resStr[5];
                    this.label11.Text = resStr[6];
                    this.label28.Text = resStr[7];
                }
            }
        }

        private void button2_Click(object sender, EventArgs e) {
            try {
                string result = motionController.Huiyuandian();
                string[] resStr = result.Split('|');
                if (resStr[0] == "false") {
                    MessageBox.Show(resStr[1]);
                } else {
                }
            } catch (Exception ex) {
                MessageBox.Show(ex.Message);
            }
        }

        private void button9_Click(object sender, EventArgs e) {
            try {
                string result = motionController.StopAll();
                string[] resStr = result.Split('|');
                if (resStr[0] == "false") {
                    MessageBox.Show(resStr[1]);
                } else {
                }
            } catch (Exception ex) {
                MessageBox.Show(ex.Message);
            }
        }

        private void button10_Click(object sender, EventArgs e) {
            if(this.label25.Text != "已连接") {
                MessageBox.Show("请先连接控制器！");
                return;
            }
            try {
                // 位置置零功能
                string result = motionController.Zhiling();
                string[] resStr = result.Split('|');
                if (resStr[0] == "false") {
                    MessageBox.Show(resStr[1]);
                }
            } catch (Exception ex) {
                MessageBox.Show(ex.Message);
            }
        }

        private void button1_Click(object sender, EventArgs e) {
            MoveSecuityPoint();
        }
        private async Task MoveSecuityPoint() {
            try {
                // 回安全位功能
                string result = motionController.HuiAnquanwei();
                string[] resStr = result.Split('|');
                if (resStr[0] == "false") {
                    MessageBox.Show(resStr[1]);
                }
            } catch (Exception ex) {
                MessageBox.Show(ex.Message);
            }
        }
        private void button11_Click(object sender, EventArgs e) {
            // 获取机械坐标
            Mark1Points.Clear();
            Mark1Points.Add(Convert.ToDouble(this.label22.Text));
            Mark1Points.Add(Convert.ToDouble(this.label23.Text));
            this.label41.Text = Mark1Points[0].ToString();
            this.label40.Text = Mark1Points[1].ToString();

            // 获取图像坐标（从TrajectoryPoints中获取第一个Mark点）
            if (trajectoryPoints.Count > 0) {
                imgMark1X = trajectoryPoints[0].X;
                imgMark1Y = trajectoryPoints[0].Y;
            }
        }

        private void button12_Click(object sender, EventArgs e) {
            // 获取机械坐标
            Mark2Points.Clear();
            Mark2Points.Add(Convert.ToDouble(this.label22.Text));
            Mark2Points.Add(Convert.ToDouble(this.label23.Text));
            this.label43.Text = Mark2Points[0].ToString();
            this.label44.Text = Mark2Points[1].ToString();

            // 获取图像坐标（从TrajectoryPoints中获取第二个Mark点）
            if (trajectoryPoints.Count > 1) {
                imgMark2X = trajectoryPoints[1].X;
                imgMark2Y = trajectoryPoints[1].Y;
            }
        }

        private void button13_Click(object sender, EventArgs e) {
            try {
                // 检查是否已采集两个mark点的机械坐标
                if (Mark1Points.Count < 2 || Mark2Points.Count < 2) {
                    MessageBox.Show("请先采集两个mark点的机械坐标");
                    return;
                }

                // 检查是否已获取mark点的图像坐标
                if (imgMark1X == 0 || imgMark1Y == 0 || imgMark2X == 0 || imgMark2Y == 0) {
                    MessageBox.Show("请先获取mark点的图像坐标");
                    return;
                }

                // 获取额外偏移量
                double xOffset = Convert.ToDouble(this.numericUpDown1.Text);
                double yOffset = Convert.ToDouble(this.numericUpDown2.Text);
                double zOffset = Convert.ToDouble(this.numericUpDown3.Text);

                // 计算标定参数（使用正确的参数顺序：图像坐标 -> 机械坐标）
                calibrationHelper.CalculateCalibration(
                    imgMark1X, imgMark1Y, Mark1Points[0], Mark1Points[1],
                    imgMark2X, imgMark2Y, Mark2Points[0], Mark2Points[1]
                );
                // 应用额外偏移量
                calibrationHelper.OffsetX += xOffset;
                calibrationHelper.OffsetY += yOffset;
                calibrationHelper.FixedZ = zOffset;
                //this.button14.Enabled = true;
                //var (mechX, mechY, mechZ) = calibrationHelper.ConvertImageToMech(lineStartPoints[0].X, lineStartPoints[0].Y);
                MessageBox.Show("标定完成！");
            } catch (Exception ex) {
                MessageBox.Show($"标定失败：{ex.Message}");
            }
        }

        // 移动到指定点
        private void MoveToPoint(double x, double y) {
            if (calibrationHelper.IsCalibrated) {
                // 转换为机械坐标
                var (mechX, mechY, mechZ) = calibrationHelper.ConvertImageToMech(x, y);

                // 移动到目标位置
                string result = motionController.Move(mechX, mechY, mechZ);

                // 输出调试信息
                //Console.WriteLine($"移动到点 ({x:F2}, {y:F2})，机械坐标 ({mechX:F2}, {mechY:F2})，结果：{result}");
            }
        }

        // 等待运动完成
        private void WaitForMotionComplete() {
            // 等待运动完成，最多等待10秒
            int maxWaitTime = 10000; // 10秒
            int waitInterval = 200; // 200毫秒
            int elapsedTime = 0;

            while (elapsedTime < maxWaitTime) {
                try {
                    // 获取运动状态
                    string result = motionController.GetSpeedAndPosition();
                    string[] resStr = result.Split('|');

                    if (resStr.Length >= 8) {
                        string motionStatus = resStr[7];
                        if (motionStatus == "停止") {
                            Console.WriteLine("运动已完成");
                            return;
                        }
                    }
                } catch (Exception ex) {
                    Console.WriteLine($"检查运动状态失败：{ex.Message}");
                }

                // 等待一段时间后再次检查
                System.Threading.Thread.Sleep(waitInterval);
                elapsedTime += waitInterval;
            }

            Console.WriteLine("等待运动完成超时");
        }

        // 执行连续插补运动
        private void ExecuteContinuousMove() {
            if (calibrationHelper.IsCalibrated && polygonPoints.Count > 0) {
                // 生成多个多边形的轨迹
                var trajectory = polygonProcessor.GenerateMultiPolygonTrajectory(polygonPoints, calibrationHelper);
                if (trajectory.Count == 0) {
                    MessageBox.Show("生成轨迹失败");
                    return;
                }

                // 执行连续插补运动，设置速度为8600
                string pointsData = string.Join(";", trajectory);
                string result = motionController.ContiMove(pointsData);

                // 显示结果
                if (result.StartsWith("true")) {
                    MessageBox.Show("多边形轨迹运动已启动");
                } else {
                    MessageBox.Show("启动多边形轨迹运动失败: " + result);
                }
            } else {
                MessageBox.Show("请先完成标定并检测到多边形");
            }
        }

        private async void button14_Click(object sender, EventArgs e) {
            ExecuteMove();
        }
        private async Task ExecuteMove() {
            if (polygonPoints.Count > 0) {
                // 执行连续插补运动
                ExecuteContinuousMove();
            } else {
                MessageBox.Show("未检测到有效形状，请先进行图像识别");
            }
        }

        private void button15_Click(object sender, EventArgs e) {
            Task.Run(async () => {
                // 移动到安全位
                await MoveSecuityPoint();
                await Task.Delay(3500);
                // 打开相机采集
                await OpenCamera();
                // 等待足够的时间让相机采集和识别多边形
                await Task.Delay(1000);
                // 停止采集
                await StopGrab();
                // 执行多边形插补运动
                await ExecuteMove();
            });
        }

        private async void button16_Click(object sender, EventArgs e) {
            StopGrab();
            button9_Click(null, null);
        }

        // 执行多边形运动轨迹
        private async void button17_Click(object sender, EventArgs e) {
            await ExecutePolygonMove();
        }

        private async Task ExecutePolygonMove() {
            if (calibrationHelper.IsCalibrated && polygonPoints.Count > 0) {
                // 生成多个多边形的轨迹
                var trajectory = polygonProcessor.GenerateMultiPolygonTrajectory(polygonPoints, calibrationHelper);
                if (trajectory.Count == 0) {
                    MessageBox.Show("生成轨迹失败");
                    return;
                }

                // 执行连续插补运动，设置速度为8600
                string pointsData = string.Join(";", trajectory);
                string result = motionController.ContiMove(pointsData);

                // 显示结果
                if (result.StartsWith("true")) {
                    MessageBox.Show("多边形轨迹运动已启动");
                } else {
                    MessageBox.Show("启动多边形轨迹运动失败: " + result);
                }
            } else {
                MessageBox.Show("请先完成标定并检测到多边形");
            }
        }

        private void button17_Click_1(object sender, EventArgs e) {
            if(motionController == null) {
                MessageBox.Show("请先初始化运动控制器");
                return;
            }
            string result = motionController.Move(0, 0, 0);
        }

        private void btnGenerate_Click(object sender, EventArgs e) {
            string text = txtInput.Text.Trim();
            if (string.IsNullOrEmpty(text)) {
                MessageBox.Show("请输入要写的文字！");
                return;
            }

            // 获取用户设置的参数
            string fontName = "SimSun";
            FontFamily fontFamily = new FontFamily(fontName);
            float fontSizePx = 100; // 固定像素大小，靠缩放控制实际尺寸
            double targetHeightMm = 12.0; // 从 NumericUpDown 控件获取
            double startX = 10.0; // 起始X坐标(mm)，可改为从配置读取
            double startY = 10.0; // 起始Y坐标(mm)

            // 生成轨迹
            _currentTrajectory = _trajectoryGenerator.GenerateTrajectory(
                text, fontFamily, fontSizePx, targetHeightMm, startX, startY);

            // 在 PictureBox 上绘制预览
            DrawPreviewOnPictureBox(_currentTrajectory);

            MessageBox.Show($"已生成 {_currentTrajectory.Count} 个轨迹点，共 {text.Length} 个字。");
        }
        private void DrawPreviewOnPictureBox(List<TextToTrajectory.Point3D> trajectory) {
            if (trajectory == null || trajectory.Count == 0) {
                pictureBoxPreview.Image = null;
                return;
            }

            int width = pictureBoxPreview.ClientSize.Width;
            int height = pictureBoxPreview.ClientSize.Height;
            Bitmap bmp = new Bitmap(width, height);

            using (Graphics g = Graphics.FromImage(bmp)) {
                g.Clear(Color.FromArgb(105, 105, 105)); // DimGray = #696969
                g.SmoothingMode = SmoothingMode.AntiAlias;

                // 计算缩放
                double minX = double.MaxValue, maxX = double.MinValue;
                double minY = double.MaxValue, maxY = double.MinValue;

                foreach (var pt in trajectory) {
                    if (pt.Z == 0) {
                        minX = Math.Min(minX, pt.X);
                        maxX = Math.Max(maxX, pt.X);
                        minY = Math.Min(minY, pt.Y);
                        maxY = Math.Max(maxY, pt.Y);
                    }
                }

                double rangeX = maxX - minX;
                double rangeY = maxY - minY;
                if (rangeX == 0 || rangeY == 0) return;

                double padding = 20;
                double scaleX = (width - 2 * padding) / rangeX;
                double scaleY = (height - 2 * padding) / rangeY;
                double scale = Math.Min(scaleX, scaleY);

                double offsetX = padding - minX * scale;
                double offsetY = padding - minY * scale;

                // 绘制轨迹：白色实线（下笔），浅灰色虚线（抬笔）
                Pen penDown = new Pen(Color.White, 2);      // 白色边界
                Pen penUp = new Pen(Color.LightGray, 1);    // 抬笔路径

                for (int i = 1; i < trajectory.Count; i++) {
                    var prev = trajectory[i - 1];
                    var curr = trajectory[i];

                    if (prev.Z != curr.Z) {
                        // 抬笔动作：画虚线
                        penUp.DashStyle = DashStyle.Dash;
                        g.DrawLine(penUp,
                            (float)(prev.X * scale + offsetX),
                            (float)(prev.Y * scale + offsetY),
                            (float)(curr.X * scale + offsetX),
                            (float)(curr.Y * scale + offsetY));
                    } else if (curr.Z == 0) {
                        // 下笔状态：画实线
                        penDown.DashStyle = DashStyle.Solid;
                        g.DrawLine(penDown,
                            (float)(prev.X * scale + offsetX),
                            (float)(prev.Y * scale + offsetY),
                            (float)(curr.X * scale + offsetX),
                            (float)(curr.Y * scale + offsetY));
                    }
                }

                // 起点标记：红色圆点
                if (trajectory.Count > 0) {
                    var start = trajectory[0];
                    g.FillEllipse(Brushes.Red,
                        (float)(start.X * scale + offsetX) - 4,
                        (float)(start.Y * scale + offsetY) - 4,
                        8, 8);
                }
            }

            pictureBoxPreview.Image = bmp;
        }
        private void btnSimulate_Click(object sender, EventArgs e) {
            if (_currentTrajectory == null || _currentTrajectory.Count == 0) {
                MessageBox.Show("请先生成预览轨迹！");
                return;
            }

            // 停止之前的动画
            timer2.Stop();

            // 保存当前预览图作为背景
            if (pictureBoxPreview.Image != null) {
                _baseBitmap = new Bitmap(pictureBoxPreview.Image);
            } else {
                MessageBox.Show("没有预览图像！");
                return;
            }

            _trajectoryForAnimation = _currentTrajectory;
            _currentPointIndex = 0;

            // 启动动画
            timer2.Start();
        }

        private void AnimationTimer_Tick(object sender, EventArgs e) {
            if (_currentPointIndex >= _trajectoryForAnimation.Count) {
                timer2.Stop();
                return;
            }

            // 创建新位图，基于原始背景
            Bitmap animBmp = new Bitmap(_baseBitmap);
            using (Graphics g = Graphics.FromImage(animBmp)) {
                g.SmoothingMode = SmoothingMode.AntiAlias;

                // 重新计算缩放参数（和 DrawPreviewOnPictureBox 一样）
                double minX = double.MaxValue, maxX = double.MinValue;
                double minY = double.MaxValue, maxY = double.MinValue;

                foreach (var pt in _trajectoryForAnimation) {
                    if (pt.Z == 0) {
                        minX = Math.Min(minX, pt.X);
                        maxX = Math.Max(maxX, pt.X);
                        minY = Math.Min(minY, pt.Y);
                        maxY = Math.Max(maxY, pt.Y);
                    }
                }

                double rangeX = maxX - minX;
                double rangeY = maxY - minY;
                if (rangeX == 0 || rangeY == 0) return;

                int width = pictureBoxPreview.ClientSize.Width;
                int height = pictureBoxPreview.ClientSize.Height;
                double padding = 20;
                double scaleX = (width - 2 * padding) / rangeX;
                double scaleY = (height - 2 * padding) / rangeY;
                double scale = Math.Min(scaleX, scaleY);
                double offsetX = padding - minX * scale;
                double offsetY = padding - minY * scale;

                // 绘制已走过的轨迹（到当前点为止）
                Pen penDown = new Pen(Color.White, 2);
                Pen penUp = new Pen(Color.LightGray, 1);

                for (int i = 1; i <= _currentPointIndex; i++) {
                    var prev = _trajectoryForAnimation[i - 1];
                    var curr = _trajectoryForAnimation[i];

                    if (prev.Z != curr.Z) {
                        penUp.DashStyle = DashStyle.Dash;
                        g.DrawLine(penUp,
                            (float)(prev.X * scale + offsetX),
                            (float)(prev.Y * scale + offsetY),
                            (float)(curr.X * scale + offsetX),
                            (float)(curr.Y * scale + offsetY));
                    } else if (curr.Z == 0) {
                        penDown.DashStyle = DashStyle.Solid;
                        g.DrawLine(penDown,
                            (float)(prev.X * scale + offsetX),
                            (float)(prev.Y * scale + offsetY),
                            (float)(curr.X * scale + offsetX),
                            (float)(curr.Y * scale + offsetY));
                    }
                }

                // 绘制当前点（高亮）
                if (_currentPointIndex < _trajectoryForAnimation.Count) {
                    var currentPt = _trajectoryForAnimation[_currentPointIndex];
                    g.FillEllipse(Brushes.Yellow,
                        (float)(currentPt.X * scale + offsetX) - 5,
                        (float)(currentPt.Y * scale + offsetY) - 5,
                        10, 10);
                }
            }

            pictureBoxPreview.Image = animBmp;
            _currentPointIndex++;
        }

        private void button19_Click(object sender, EventArgs e) {
            timer2.Stop();
        }

        //轨迹优化方法（仅合并连续横线/竖线，保留Z轴逻辑）
        private List<TextToTrajectory.Point3D> OptimizeTrajectory(List<TextToTrajectory.Point3D> originalTrajectory) {
            if (originalTrajectory == null || originalTrajectory.Count <= 2)
                return originalTrajectory;

            List<TextToTrajectory.Point3D> optimized = new List<TextToTrajectory.Point3D>();
            optimized.Add(originalTrajectory[0]); // 第一个点直接加

            for (int i = 1; i < originalTrajectory.Count - 1; i++) {
                TextToTrajectory.Point3D prev = optimized[optimized.Count - 1];
                TextToTrajectory.Point3D curr = originalTrajectory[i];
                TextToTrajectory.Point3D next = originalTrajectory[i + 1];

                // 核心规则：仅当Z轴相同（同一段落笔/抬笔），且三点共线（横线或竖线）时，跳过中间点
                bool isSameZ = Math.Abs(prev.Z - curr.Z) < 0.001 && Math.Abs(curr.Z - next.Z) < 0.001;
                bool isHorizontalLine = Math.Abs(prev.Y - curr.Y) < 0.001 && Math.Abs(curr.Y - next.Y) < 0.001; // Y相同：横线
                bool isVerticalLine = Math.Abs(prev.X - curr.X) < 0.001 && Math.Abs(curr.X - next.X) < 0.001;   // X相同：竖线

                if (isSameZ && (isHorizontalLine || isVerticalLine)) {
                    // 三点共线，跳过当前中间点，不加入优化列表
                    continue;
                } else {
                    // 不共线，加入当前点
                    optimized.Add(curr);
                }
            }

            optimized.Add(originalTrajectory[originalTrajectory.Count - 1]); // 最后一个点直接加
            return optimized;
        }

        private void button18_Click(object sender, EventArgs e) {
            if (_currentTrajectory.Count > 0) {
                double offsetx = Convert.ToDouble(this.numericUpDown7.Value);
                double offsety = Convert.ToDouble(this.numericUpDown8.Value);
                double offsetz = Convert.ToDouble(this.numericUpDown9.Value);
                try {
                    // 【仅新增这一行】在执行前优化轨迹，合并连续横线/竖线

                    List<string> list = new List<string>();
                    //List<TextToTrajectory.Point3D> optimizedTrajectory = OptimizeTrajectory(_currentTrajectory);
                    for (int i = 0; i < _currentTrajectory.Count; i++) {
                        list.Add($"{_currentTrajectory[i].X * PULSES_PER_MM + offsetx:F2},{_currentTrajectory[i].Y * PULSES_PER_MM + offsety:F2},{offsetz+ _currentTrajectory[i].Z:F2}");
                        if (i == _currentTrajectory.Count - 1) {
                            list.Add($"{_currentTrajectory[i].X * PULSES_PER_MM + offsetx:F2},{_currentTrajectory[i].Y * PULSES_PER_MM + offsety:F2},0");
                        }
                    }
                    //foreach (var trajectory in _currentTrajectory) {
                    //    //list.Add($"{trajectory.X* PULSES_PER_MM + offsetx:F2},{trajectory.Y * PULSES_PER_MM + offsety:F2},{trajectory.Z * PULSES_PER_MM + offsetz:F2}");
                    //    list.Add($"{trajectory.X * PULSES_PER_MM + offsetx:F2},{trajectory.Y * PULSES_PER_MM + offsety:F2},{offsetz:F2}");
                    //}
                    string pointsData = string.Join(";", list);
                    string result = motionController.ContiMove(pointsData, 1);
                } catch (Exception ex) {
                    MessageBox.Show("执行写字运动失败:" + ex.Message);
                }
            }
        }

        private void button20_Click(object sender, EventArgs e) {
            this.label50.Text = label22.Text;
            this.label49.Text = label23.Text;
        }
    }
}