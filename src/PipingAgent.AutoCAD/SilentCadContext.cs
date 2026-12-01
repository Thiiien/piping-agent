using System;
using System.Collections.Generic;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace PipingAgent.AutoCAD
{
    /// <summary>
    /// Ngữ cảnh thực thi CAD tự động không gián đoạn (Silent CAD Automation Context), ADR-28.
    /// Tự động tắt các hộp thoại tương tác native (FILEDIA, CMDECHO) và kích hoạt nhận diện nét chữ SHX (PDFSHX),
    /// tự động khôi phục 100% nguyên trạng biến môi trường CAD của người dùng khi kết thúc.
    /// </summary>
    public sealed class SilentCadContext : IDisposable
    {
        private readonly Dictionary<string, object> _originalValues = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        public SilentCadContext()
        {
            SetSafe("FILEDIA", (short)0);
            SetSafe("CMDECHO", (short)0);
            SetSafe("PDFSHX", (short)1);
        }

        private void SetSafe(string varName, object silentValue)
        {
            try
            {
                var orig = AcApp.GetSystemVariable(varName);
                if (orig != null)
                {
                    _originalValues[varName] = orig;
                    AcApp.SetSystemVariable(varName, silentValue);
                }
            }
            catch
            {
                // Bỏ qua nếu biến hệ thống không được hỗ trợ trên phiên bản AutoCAD này
            }
        }

        public void Dispose()
        {
            foreach (var kvp in _originalValues)
            {
                try
                {
                    AcApp.SetSystemVariable(kvp.Key, kvp.Value);
                }
                catch
                {
                    // Bỏ qua lỗi khôi phục
                }
            }
        }
    }
}
