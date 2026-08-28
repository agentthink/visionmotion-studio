using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace WindowsFormsApp.Helper {
    public class TextToTrajectory {
        // 定义轨迹点结构 完全保留原有定义
        public struct Point3D {
            public double X;
            public double Y;
            public double Z; // Z=0 表示下笔，Z>0 表示抬笔高度

            public Point3D(double x, double y, double z) {
                X = x;
                Y = y;
                Z = z;
            }
        }

        /// <summary>
        /// 逐字生成轨迹，字首字尾强制抬笔
        /// </summary>
        public List<Point3D> GenerateTrajectory(
            string text,
            FontFamily fontFamily,
            float fontSizePx,
            double targetHeightMm,
            double startX,
            double startY,
            double penUpHeight = 5.0) {
            if (string.IsNullOrWhiteSpace(text))
                return new List<Point3D>();

            List<Point3D> finalTrajectory = new List<Point3D>();
            double currentX = startX; // 记录当前字的起始X位置
            bool isFirstChar = true;

            //逐字处理
            foreach (char c in text) {
                if (char.IsWhiteSpace(c)) {
                    // 遇到空格，简单偏移X坐标，跳过
                    currentX += targetHeightMm * 0.5f; // 空格宽度设为字高的一半
                    continue;
                }

                // 调用私有方法，生成单个字的原始轨迹（完全保留原有逻辑）
                List<Point3D> charTrajectory = GenerateSingleCharTrajectory(
                    c.ToString(), fontFamily, fontSizePx, targetHeightMm, currentX, startY, penUpHeight);

                if (charTrajectory.Count == 0)
                    continue;

                // 字首处理：强制抬笔
                if (!isFirstChar && finalTrajectory.Count > 0) {
                    // 1. 上一个字的终点抬笔
                    Point3D lastEnd = finalTrajectory[finalTrajectory.Count - 1];
                    finalTrajectory.Add(new Point3D(lastEnd.X, lastEnd.Y, 1000));

                    // 2. 抬笔空走到当前字的起点上方
                    Point3D newStart = charTrajectory[0];
                    finalTrajectory.Add(new Point3D(newStart.X, newStart.Y, 1000));
                }

                // 加入当前字的所有原始轨迹
                finalTrajectory.AddRange(charTrajectory);

                // 字尾处理：强制抬笔
                Point3D charEnd = charTrajectory[charTrajectory.Count - 1];
                // 避免重复抬笔（如果原始轨迹最后已经是抬笔状态，则不加）
                if (Math.Abs(charEnd.Z - penUpHeight) > 0.001) {
                    finalTrajectory.Add(new Point3D(charEnd.X, charEnd.Y, 1000));
                }

                // 更新下一个字的起始X位置（简单字间距处理）
                // 这里用单个字的边界框宽度 + 10% 字高作为间距
                using (Bitmap bmp = new Bitmap(1, 1))
                using (Graphics g = Graphics.FromImage(bmp)) {
                    GraphicsPath path = new GraphicsPath();
                    Font font = new Font(fontFamily, fontSizePx, FontStyle.Regular, GraphicsUnit.Pixel);
                    path.AddString(c.ToString(), fontFamily, (int)FontStyle.Regular, fontSizePx, new PointF(0, 0), StringFormat.GenericDefault);
                    RectangleF bounds = path.GetBounds();
                    double scale = targetHeightMm / bounds.Height;
                    currentX += (bounds.Width * scale) + (targetHeightMm * 0.1f); // 字宽 + 10%字高间距
                }

                isFirstChar = false;
            }

            return finalTrajectory;
        }

        // 仅改名为生成单字
        private List<Point3D> GenerateSingleCharTrajectory(
            string singleChar,
            FontFamily fontFamily,
            float fontSizePx,
            double targetHeightMm,
            double startX,
            double startY,
            double penUpHeight) {
            //  singleChar 保证是单个非空字符
            List<Point3D> finalTrajectory = new List<Point3D>();

            using (Bitmap bmp = new Bitmap(600, 500)) // 足够大的画布
            using (Graphics g = Graphics.FromImage(bmp)) {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.White);

                // 创建字体路径
                GraphicsPath path = new GraphicsPath();
                Font font = new Font(fontFamily, fontSizePx, FontStyle.Regular, GraphicsUnit.Pixel);

                // 计算绘制位置（左上角留白）
                PointF drawPoint = new PointF(20, 20);
                path.AddString(singleChar, fontFamily, (int)FontStyle.Regular, fontSizePx, drawPoint, StringFormat.GenericDefault);

                // 扁平化：将曲线转为密集直线段
                path.Flatten(new Matrix(), 0.3f); // flatness=0.3，平衡平滑度与点数

                // 获取边界框用于缩放
                RectangleF bounds = path.GetBounds();
                if (bounds.Width <= 0 || bounds.Height <= 0)
                    return new List<Point3D>();

                // 计算缩放比例：目标高度 / 当前像素高度
                double scale = targetHeightMm / bounds.Height;

                // 遍历所有点和类型
                PointF[] points = path.PathPoints;
                byte[] types = path.PathTypes;

                bool isFirstPointOfStroke = true; // 标记是否是新笔画的第一个点

                for (int i = 0; i < points.Length; i++) {
                    PointF p = points[i];
                    byte type = types[i];

                    // 判断是否是新笔画开始（PathTypeStart = 0）
                    if ((type & 0x00) == 0x00) // PathTypeStart
                    {
                        // 如果不是整个路径的第一个点，则先抬笔
                        if (!isFirstPointOfStroke && finalTrajectory.Count > 0) {
                            // 抬笔到当前位置上方
                            double lastX = finalTrajectory[finalTrajectory.Count - 1].X;
                            double lastY = finalTrajectory[finalTrajectory.Count - 1].Y;
                            finalTrajectory.Add(new Point3D(lastX, lastY, 0));
                        }

                        // 下笔到当前点
                        double x_mm = (p.X - bounds.Left) * scale;
                        double y_mm = (p.Y - bounds.Top) * scale; //  // Y轴翻转

                        finalTrajectory.Add(new Point3D(startX + x_mm, startY + y_mm, 0.0)); // 下笔
                        isFirstPointOfStroke = false;
                    } else {
                        // 普通点，直接连接（保持下笔状态）
                        double x_mm = (p.X - bounds.Left) * scale;
                        double y_mm = (bounds.Bottom - p.Y) * scale;

                        finalTrajectory.Add(new Point3D(startX + x_mm, startY + y_mm, 1000));
                    }
                }

                // 最后抬笔
                //if (finalTrajectory.Count > 0) {
                //    double lastX = finalTrajectory[finalTrajectory.Count - 1].X;
                //    double lastY = finalTrajectory[finalTrajectory.Count - 1].Y;
                //    finalTrajectory.Add(new Point3D(lastX, lastY, 1000));
                //}
            }

            return finalTrajectory;
        }
    }
}