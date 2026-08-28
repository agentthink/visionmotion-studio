using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Point = OpenCvSharp.Point;
using OpenCvSharp.Extensions;
namespace WindowsFormsApp.Helper {
    public class ImageProcessor {
        private List<Point2f> lineStartPoints = new List<Point2f>();
        private List<Point2f> lineEndPoints = new List<Point2f>();
        
        // 直线信息辅助类
        private class LineInfo {
            public Point2f StartPoint { get; set; }
            public Point2f EndPoint { get; set; }
            public double Length { get; set; }
            public OpenCvSharp.Point Pt1 { get; set; }
            public OpenCvSharp.Point Pt2 { get; set; }
        }
        
        // 坐标转换方法：将翻转后的图像坐标转换为原始图像坐标
        public Point2f ConvertFlippedToOriginal(Point2f flippedPoint, int imageWidth, int imageHeight) {
            // 由于使用了 FlipMode.XY，需要同时翻转X和Y坐标
            float originalX = imageWidth - flippedPoint.X;
            float originalY = imageHeight - flippedPoint.Y;
            return new Point2f(originalX, originalY);
        }
        // 识别结果类，用于传递给 UI
        public class ProcessResult {
            public Bitmap VisualImage { get; set; } // 带标注的图像
            public List<Point2f> TrajectoryPoints { get; set; } // mark点坐标集合
            public List<Point2f> lineStartPoints { get; set; } // 直线点坐标集合
            public List<Point2f> lineEndPoints { get; set; } // 直线点坐标集合
        }

        public ProcessResult ProcessTrack(Mat src) {
            if (src.Empty()) return null;

            // 清空之前的直线坐标
            lineStartPoints.Clear();
            lineEndPoints.Clear();

            // 1. 水平镜像翻转
            Mat flippedSrc = new Mat();
            Cv2.Flip(src, flippedSrc, FlipMode.XY);

            // 2. 预处理：高斯滤波降噪（修改为使用 flippedSrc）
            Mat blur = new Mat();
            Cv2.GaussianBlur(flippedSrc, blur, new OpenCvSharp.Size(5, 5), 0);

            // 3. 二值化：自适应阈值（更适合不同光照条件）
            Mat binary = new Mat();
            // 调整自适应阈值的块大小和常数
            // 调整自适应阈值的块大小和常数
            Cv2.AdaptiveThreshold(blur, binary, 255,
    AdaptiveThresholdTypes.GaussianC,
    ThresholdTypes.BinaryInv, 41, 15);  // 增大块大小和常数

            // 4. 形态学操作：膨胀和腐蚀，去除噪声
            Mat kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new OpenCvSharp.Size(3, 3));
            Cv2.MorphologyEx(binary, binary, MorphTypes.Close, kernel);

            // 5. 寻找轮廓
            OpenCvSharp.Point[][] contours;
            HierarchyIndex[] hierarchy;
            Cv2.FindContours(binary, out contours, out hierarchy,
                RetrievalModes.External,
                ContourApproximationModes.ApproxSimple);

            List<Point2f> points = new List<Point2f>();
            Mat resultImg = new Mat();
            Cv2.CvtColor(flippedSrc, resultImg, ColorConversionCodes.GRAY2BGR);

            // 存储所有识别到的直线信息
            List<LineInfo> lines = new List<LineInfo>();
            
            foreach (var contour in contours) {
                // 过滤掉太小的杂点
                double area = Cv2.ContourArea(contour);
                if (area < 500) continue;  // 建议从500降到200

                // 计算最小外接矩形
                RotatedRect rotatedRect = Cv2.MinAreaRect(contour);
                float width = rotatedRect.Size.Width;
                float height = rotatedRect.Size.Height;

                if (width < 1 || height < 1) continue;

                float aspectRatio = Math.Max(width, height) / Math.Min(width, height);

                // 判断是圆还是直线
                if (aspectRatio < 2.0) {
                    //  圆形处理
                    OpenCvSharp.Point2f center;
                    float radius;
                    Cv2.MinEnclosingCircle(contour, out center, out radius);

                    double circleArea = Math.PI * radius * radius;
                    double areaRatio = area / circleArea;
                    if (areaRatio < 0.7) continue;  // 放宽到0.5
                    // 转换为原始图像坐标
                    Point2f originalCenter = ConvertFlippedToOriginal(center, src.Width, src.Height);
                    // 保存mark点（原始坐标）
                    points.Add(originalCenter);

                    // 绘制圆形（绿色）
                    Cv2.Circle(resultImg, (OpenCvSharp.Point)center, (int)radius, new Scalar(0, 255, 0), 2);
                    // 标注圆心（红色）
                    Cv2.Circle(resultImg, (OpenCvSharp.Point)center, 5, new Scalar(0, 0, 255), -1);
                    // 坐标文字（使用原始坐标）
                    Cv2.PutText(resultImg, $"({(int)originalCenter.X},{(int)originalCenter.Y})",
                        new OpenCvSharp.Point((int)center.X + 15, (int)center.Y + 15),
                        HersheyFonts.HersheySimplex, 1.0, new Scalar(0, 255, 255), 2);

                } else if (aspectRatio > 3.0) {
                    // 直线处理 

                    // 1. 过滤短小的杂点（增加长度过滤）
                    double perimeter = Cv2.ArcLength(contour, true);
                    if (perimeter < 100) continue;

                    // 2. 用最小二乘法拟合直线
                    Line2D lineParams = Cv2.FitLine(contour, DistanceTypes.L2, 0, 0.01, 0.01);
                    float vx = (float)lineParams.Vx;
                    float vy = (float)lineParams.Vy;
                    float x0 = (float)lineParams.X1;
                    float y0 = (float)lineParams.Y1;

                    // 3. 增加直线度判断
                    double totalDist = 0;
                    foreach (var pt in contour) {
                        double dist = Math.Abs(vy * (pt.X - x0) - vx * (pt.Y - y0));
                        totalDist += dist;
                    }
                    double avgDist = totalDist / contour.Length;

                    if (avgDist > 5) continue;

                    // 4. 优化：使用轮廓的实际点计算直线端点
                    // 找到轮廓上距离最远的两个点作为直线端点
                    double maxDistance = 0;
                    OpenCvSharp.Point farPoint1 = new OpenCvSharp.Point();
                    OpenCvSharp.Point farPoint2 = new OpenCvSharp.Point();
                    
                    for (int i = 0; i < contour.Length; i++) {
                        for (int j = i + 1; j < contour.Length; j++) {
                            double distance = Math.Sqrt(
                                Math.Pow(contour[i].X - contour[j].X, 2) + 
                                Math.Pow(contour[i].Y - contour[j].Y, 2)
                            );
                            if (distance > maxDistance) {
                                maxDistance = distance;
                                farPoint1 = contour[i];
                                farPoint2 = contour[j];
                            }
                        }
                    }
                    
                    OpenCvSharp.Point pt1 = farPoint1;
                    OpenCvSharp.Point pt2 = farPoint2;
                    
                    // 计算直线长度
                    double length = Math.Sqrt(Math.Pow(pt2.X - pt1.X, 2) + Math.Pow(pt2.Y - pt1.Y, 2));
                    
                    // 存储直线信息
                    lines.Add(new LineInfo {
                        StartPoint = new Point2f(pt1.X, pt1.Y),
                        EndPoint = new Point2f(pt2.X, pt2.Y),
                        Length = length,
                        Pt1 = pt1,
                        Pt2 = pt2
                    });
                }
            }
            
            // 只保留最长的直线
            if (lines.Count > 0) {
                // 按长度排序，取最长的
                LineInfo longestLine = lines.OrderByDescending(l => l.Length).First();
                
                // 绘制最长的直线
                Cv2.Line(resultImg, longestLine.Pt1, longestLine.Pt2, new Scalar(255, 0, 0), 2);
                
                // 转换为原始图像坐标
                Point2f originalStart = ConvertFlippedToOriginal(longestLine.StartPoint, src.Width, src.Height);
                Point2f originalEnd = ConvertFlippedToOriginal(longestLine.EndPoint, src.Width, src.Height);
                
                // 只添加最长直线的端点（原始坐标）
                lineStartPoints.Add(originalStart);
                lineEndPoints.Add(originalEnd);
            }

            Bitmap resultBitmap = resultImg.ToBitmap();

            // 释放内存
            blur.Dispose();
            binary.Dispose();
            kernel.Dispose();
            resultImg.Dispose();

            return new ProcessResult { VisualImage = resultBitmap, TrajectoryPoints = points , lineStartPoints = lineStartPoints ,lineEndPoints=lineEndPoints};
        }
    }
}
