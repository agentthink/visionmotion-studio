using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Point = OpenCvSharp.Point;
using OpenCvSharp.Extensions;

namespace WindowsFormsApp.Helper {
    public class PolygonProcessor {
        private List<List<Point2f>> polygonPoints = new List<List<Point2f>>();
        private object lockObj = new object();

        // Mark点信息类，用于存储mark点的信息
        private class MarkPointInfo {
            public Point2f Center { get; set; } // 翻转后的中心坐标
            public Point2f OriginalCenter { get; set; } // 原始图像中的中心坐标
            public float Radius { get; set; } // 半径
            public double Circularity { get; set; } // 圆形度（面积比）
        }

        // 坐标转换方法：将翻转后的图像坐标转换为原始图像坐标
        public Point2f ConvertFlippedToOriginal(Point2f flippedPoint, int imageWidth, int imageHeight) {
            float originalX = imageWidth - flippedPoint.X;
            float originalY = imageHeight - flippedPoint.Y;
            return new Point2f(originalX, originalY);
        }

        // 多边形结果类
        public class PolygonResult {
            public Bitmap VisualImage { get; set; }
            public List<List<Point2f>> PolygonPoints { get; set; } // 多边形顶点坐标集合
            public List<Point2f> TrajectoryPoints { get; set; } // mark点坐标集合
        }

        public PolygonResult ProcessPolygon(Mat src) {
            if (src.Empty()) return null;

            lock (lockObj) {
                // 清空之前的多边形坐标
                polygonPoints.Clear();
                List<Point2f> trajectoryPoints = new List<Point2f>();

                // 1. 水平镜像翻转
                Mat flippedSrc = new Mat();
                Cv2.Flip(src, flippedSrc, FlipMode.XY);

                // 2. 预处理：高斯滤波降噪
                Mat blur = new Mat();
                Cv2.GaussianBlur(flippedSrc, blur, new OpenCvSharp.Size(3, 3), 0);

                // 3. 二值化：尝试Otsu阈值方法
                Mat binary = new Mat();
                Cv2.Threshold(blur, binary, 0, 255, ThresholdTypes.BinaryInv | ThresholdTypes.Otsu);

                // 4. 形态学操作：膨胀和腐蚀，去除噪声
                Mat kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(2, 2));
                Cv2.MorphologyEx(binary, binary, MorphTypes.Close, kernel);

                // 5. 寻找轮廓
                OpenCvSharp.Point[][] contours;
                HierarchyIndex[] hierarchy;
                Cv2.FindContours(binary, out contours, out hierarchy,
                    RetrievalModes.External,
                    ContourApproximationModes.ApproxSimple);

                Mat resultImg = new Mat();
                Cv2.CvtColor(flippedSrc, resultImg, ColorConversionCodes.GRAY2BGR);

                // 存储mark点信息，用于排序和筛选
                List<MarkPointInfo> markPoints = new List<MarkPointInfo>();

                // 存储已识别的mark点中心，用于去重
                List<Point2f> detectedMarkCenters = new List<Point2f>();

                //过滤参数配置
                int edgeMargin = 10; // 边缘安全距离
                double minAreaRatio = 0.001; // 最小面积占比（图像总面积的千分之一）
                int minRectSize = 20; // 外接矩形最小宽高
                double minArea = src.Width * src.Height * minAreaRatio;

                foreach (var contour in contours) {
                    double area = Cv2.ContourArea(contour);
                    if (area < 500) continue;

                    // 先计算最小外接圆和圆形度，优先判断是否为mark圆
                    Cv2.MinEnclosingCircle(contour, out Point2f center, out float radius);
                    double circleArea = Math.PI * radius * radius;
                    double circularity = area / circleArea;

                    // Mark点处理逻辑
                    if (circularity >= 0.6) {
                        bool isDuplicate = false;
                        foreach (var existingCenter in detectedMarkCenters) {
                            double distance = Math.Sqrt(Math.Pow(center.X - existingCenter.X, 2) + Math.Pow(center.Y - existingCenter.Y, 2));
                            if (distance < radius * 0.5) {
                                isDuplicate = true;
                                break;
                            }
                        }

                        if (isDuplicate) continue;
                        detectedMarkCenters.Add(center);

                        Point2f originalCenter = ConvertFlippedToOriginal(center, src.Width, src.Height);
                        markPoints.Add(new MarkPointInfo {
                            Center = center,
                            OriginalCenter = originalCenter,
                            Radius = radius,
                            Circularity = circularity
                        });
                    } else {
                        // 多边形处理逻辑
                        Rect boundingRect = Cv2.BoundingRect(contour);

                        // 1. 边界过滤
                        if (boundingRect.X < edgeMargin
                            || boundingRect.Y < edgeMargin
                            || boundingRect.Right > src.Width - edgeMargin
                            || boundingRect.Bottom > src.Height - edgeMargin) {
                            continue;
                        }

                        // 2. 动态面积过滤
                        if (area < minArea) continue;

                        // 3. 外接矩形尺寸过滤
                        if (boundingRect.Width < minRectSize || boundingRect.Height < minRectSize) continue;

                        // 多边形拟合
                        double perimeter = Cv2.ArcLength(contour, true);
                        double epsilon = perimeter * 0.015;
                        OpenCvSharp.Point[] approx = Cv2.ApproxPolyDP(contour, epsilon, true);

                        // 顶点数过滤
                        if (approx.Length < 3 || approx.Length > 12) continue;

                        // 绘制多边形
                        Cv2.Polylines(resultImg, new OpenCvSharp.Point[][] { approx }, true, new Scalar(0, 255, 0), 2);

                        // 保存坐标
                        List<Point2f> polygon = new List<Point2f>();
                        for (int i = 0; i < approx.Length; i++) {
                            Point2f point = new Point2f(approx[i].X, approx[i].Y);
                            Point2f originalPoint = ConvertFlippedToOriginal(point, src.Width, src.Height);
                            polygon.Add(originalPoint);
                            Cv2.Circle(resultImg, approx[i], 3, new Scalar(0, 0, 255), -1);
                        }

                        polygonPoints.Add(polygon);
                    }
                }

                // Mark点排序与绘制
                var topMarkPoints = markPoints.OrderByDescending(m => m.Circularity).Take(2).ToList();
                foreach (var markPoint in topMarkPoints) {
                    trajectoryPoints.Add(markPoint.OriginalCenter);
                    Cv2.Circle(resultImg, (OpenCvSharp.Point)markPoint.Center, (int)markPoint.Radius, new Scalar(0, 255, 0), 2);
                    Cv2.Circle(resultImg, (OpenCvSharp.Point)markPoint.Center, 5, new Scalar(0, 0, 255), -1);
                    Cv2.PutText(resultImg, $"({(int)markPoint.OriginalCenter.X},{(int)markPoint.OriginalCenter.Y})",
                        new OpenCvSharp.Point((int)markPoint.Center.X + 15, (int)markPoint.Center.Y + 15),
                        HersheyFonts.HersheySimplex, 1.0, new Scalar(0, 255, 255), 2);
                }

                Bitmap resultBitmap = resultImg.ToBitmap();

                // 释放资源
                blur.Dispose();
                binary.Dispose();
                kernel.Dispose();
                resultImg.Dispose();
                flippedSrc.Dispose();

                return new PolygonResult {
                    VisualImage = resultBitmap,
                    PolygonPoints = polygonPoints,
                    TrajectoryPoints = trajectoryPoints
                };
            }
        }

        // 生成多边形运动轨迹
        public List<string> GeneratePolygonTrajectory(List<Point2f> polygon, CalibrationHelper calibration) {
            List<string> trajectory = new List<string>();

            if (polygon == null || polygon.Count < 3 || !calibration.IsCalibrated) {
                return trajectory;
            }

            double zDown = -35000;
            double zUp = 0;

            // 移动到多边形第一个点上方
            var firstPoint = polygon[0];
            var (firstMechX, firstMechY, _) = calibration.ConvertImageToMech(firstPoint.X, firstPoint.Y);
            trajectory.Add($"{firstMechX:F2},{firstMechY:F2},{zUp}");

            // 下降到工作高度
            trajectory.Add($"{firstMechX:F2},{firstMechY:F2},{zDown}");

            // 走完整个多边形
            for (int i = 1; i < polygon.Count; i++) {
                var point = polygon[i];
                var (mechX, mechY, _) = calibration.ConvertImageToMech(point.X, point.Y);
                trajectory.Add($"{mechX:F2},{mechY:F2},{zDown}");
            }

            // 回到起点
            trajectory.Add($"{firstMechX:F2},{firstMechY:F2},{zDown}");

            // 抬起到安全高度
            trajectory.Add($"{firstMechX:F2},{firstMechY:F2},{zUp}");

            return trajectory;
        }

        // 生成多个多边形的运动轨迹
        public List<string> GenerateMultiPolygonTrajectory(List<List<Point2f>> polygons, CalibrationHelper calibration) {
            List<string> trajectory = new List<string>();

            if (polygons == null || polygons.Count == 0 || !calibration.IsCalibrated) {
                return trajectory;
            }

            double zDown = -35000;
            double zUp = 0;

            // 处理每个多边形
            foreach (var polygon in polygons) {
                if (polygon.Count < 3) continue;

                // 移动到多边形第一个点上方
                var firstPoint = polygon[0];
                var (firstMechX, firstMechY, _) = calibration.ConvertImageToMech(firstPoint.X, firstPoint.Y);
                trajectory.Add($"{firstMechX:F2},{firstMechY:F2},{zUp}");

                // 下降到工作高度
                trajectory.Add($"{firstMechX:F2},{firstMechY:F2},{zDown}");

                // 走完整个多边形
                for (int i = 1; i < polygon.Count; i++) {
                    var point = polygon[i];
                    var (mechX, mechY, _) = calibration.ConvertImageToMech(point.X, point.Y);
                    trajectory.Add($"{mechX:F2},{mechY:F2},{zDown}");
                }

                // 回到起点
                trajectory.Add($"{firstMechX:F2},{firstMechY:F2},{zDown}");

                // 抬起到安全高度
                trajectory.Add($"{firstMechX:F2},{firstMechY:F2},{zUp}");
            }

            return trajectory;
        }
    }
}