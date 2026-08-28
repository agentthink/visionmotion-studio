using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WindowsFormsApp.Helper {
    public class CalibrationHelper {
        // 标定参数
        public double ScaleX { get; set; } = 39.317184194400348;
        public double ScaleY { get; set; } = 32.990371033363616;
        public double OffsetX { get; set; } = -51360.966501827606;
        public double OffsetY { get; set; } = -56694.789057774877;
        public double FixedZ { get; set; }
        public bool IsCalibrated { get; set; }

        // 配置文件路径
        private string configFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "calibration.json");

        // 构造函数
        public CalibrationHelper() {
            LoadCalibration();
        }

        // 计算标定参数
        public void CalculateCalibration(
            double imgX1, double imgY1, double mechX1, double mechY1,
            double imgX2, double imgY2, double mechX2, double mechY2) {

            // 计算图像坐标差
            double dxImg = imgX2 - imgX1;
            double dyImg = imgY2 - imgY1;

            // 计算机械坐标差
            double dxMech = mechX2 - mechX1;
            double dyMech = mechY2 - mechY1;

            // 计算比例因子
            if (dxImg != 0) ScaleX = dxMech / dxImg;
            if (dyImg != 0) ScaleY = dyMech / dyImg;

            // 计算原点偏移
            OffsetX = mechX1 - (imgX1 * ScaleX);
            OffsetY = mechY1 - (imgY1 * ScaleY);

            IsCalibrated = true;
            SaveCalibration();
        }

        // 图像坐标转机械坐标
        public (double MechX, double MechY, double MechZ) ConvertImageToMech(double imgX, double imgY, double z = 0) {
            if (!IsCalibrated) {
                throw new Exception("系统未标定");
            }

            double mechX = imgX * ScaleX + OffsetX;
            double mechY = imgY * ScaleY + OffsetY;
            double mechZ = z;

            return (mechX, mechY, mechZ);
        }

        // 保存标定参数到文件
        public void SaveCalibration() {
            try {
                var calibrationData = new {
                    ScaleX,
                    ScaleY,
                    OffsetX,
                    OffsetY,
                    FixedZ,
                    IsCalibrated
                };

                string json = JsonConvert.SerializeObject(calibrationData, Formatting.Indented);
                File.WriteAllText(configFilePath, json);
            } catch (Exception ex) {
                Console.WriteLine("保存标定参数失败: " + ex.Message);
            }
        }

        // 从文件加载标定参数
        public void LoadCalibration() {
            try {
                if (File.Exists(configFilePath)) {
                    string json = File.ReadAllText(configFilePath);
                    var calibrationData = JsonConvert.DeserializeObject<dynamic>(json);

                    ScaleX = calibrationData.ScaleX;
                    ScaleY = calibrationData.ScaleY;
                    OffsetX = calibrationData.OffsetX;
                    OffsetY = calibrationData.OffsetY;
                    FixedZ = calibrationData.FixedZ;
                    IsCalibrated = calibrationData.IsCalibrated;
                }
            } catch (Exception ex) {
                Console.WriteLine("加载标定参数失败: " + ex.Message);
                // 加载失败时使用默认值
                IsCalibrated = true;
            }
        }
    }
}
