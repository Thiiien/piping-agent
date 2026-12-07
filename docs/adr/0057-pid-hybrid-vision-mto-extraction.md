# ADR-0057: Bóc tách MTO từ P&ID bằng AI Vision + OCR Lai ghép, Modal Chỉnh sửa và Xuất Excel/PDF

- **Status:** accepted
- **Ngày:** 2026-12-07

## Bối cảnh

Kỹ sư đường ống cần bóc tách danh mục thiết bị nội tuyến và khí cụ từ bản vẽ sơ đồ công nghệ **P&ID** (như [P&ID.pdf](../../docs/dataTemplate/P&ID.pdf) gồm bìa, revision log, `Legend Sheet` và nhiều tờ sơ đồ khổ A3) ngay từ giao diện Ribbon AutoCAD qua một cửa sổ Modal độc lập.

Khác với `MATLIST` của bản vẽ `Isometric Drawing`, bản vẽ `P&ID` không biểu diễn cút/tê/bích thông thường của tuyến ống mà tập trung vào **Valves**, **Inline Specialty Components** (lọc, côn thu, kính hở, đĩa nổ, bẫy hơi, orifice plate) và **Instruments**; nhiều ký hiệu van không có tên văn bản kèm theo nên chỉ nhận diện được chính xác khi kết hợp đồ họa với `Legend Sheet`.

## Quyết định

1. **Phạm vi đối tượng & Mô hình dữ liệu (`PipingAgent.Core/Pid/`)**:
   - Bóc và thống kê theo 3 nhóm chuẩn (`Valve`, `InlineComponent`, `Instrument`), thống nhất dùng `Component` thay cho `Fitting` theo [GLOSSARY.md](../../GLOSSARY.md).
   - Loại bỏ các mục đánh dấu `DELETED`; giữ các mục `By Others / Existing` và `Hold` kèm cờ `ScopeStatus` (`InScope`, `ByOthers`, `Hold`).
   - Kế thừa `Size/DN` và `PipingSpec` từ tuyến ống chủ đi qua đối tượng (giữ `Unknown` nếu không chắc chắn); giữ nguyên số đếm theo ký hiệu hiển thị và ghi chú các cụm như `TYP.`, `MANIFOLD` vào cột `Notes`.
   - Cung cấp 2 góc nhìn đồng bộ: **Bảng Tổng hợp MTO** (gom theo `Category + Type + SizeText + PipingSpec + Rating`) và **Bảng Chi tiết** (từng hạng mục kèm `Tag`, `LineNumber`, `Trang`, `Độ tin cậy`).

2. **Luồng nhận diện lai ghép (`PdfPig` / `RapidOCR` + Vision AI)**:
   - **Phân loại trang trước (Page Triage)**: Dùng `PdfPig` đọc lớp văn bản thô để tự phân loại `Cover`, `RevisionLog`, `Legend`, `Diagram`; mặc định bỏ qua `Cover`/`RevisionLog`, đánh dấu `Legend` làm ngữ cảnh tham chiếu và chọn các trang `Diagram`.
   - **Render & Chia lưới ảnh (`tools/pdf_ocr.py`)**: Hỗ trợ 2 chế độ: **Chính xác cao** (mặc định: render PNG độ phân giải cao và cắt lưới `2×2` chồng lấn + chạy `RapidOCR` nếu trang là bản scan ít chữ vector, sau đó khử đếm trùng ở vùng giao thoa theo `Tag` và tọa độ chuẩn hóa) và **Nhanh** (1 ảnh toàn trang).
   - **Mở rộng Vision cho `AgentHost`**: `OpenAiCompatibleProvider` hỗ trợ tin nhắn đa phương thức (`image_url` base64 PNG) và phương thức RPC `pid.extract` (đảm bảo `max_tokens >= 12000` cho các model có bước suy luận); `AgentConfig` bổ sung trường tùy chọn `VisionModel`, truy vấn danh sách model hỗ trợ ảnh từ `/v1/models` cho ComboBox trên Modal và tự lưu lại lựa chọn của người dùng vào `agent.json`, đồng thời bắt các mã lỗi `400/404/422` khi gặp model text-only.

3. **Giao diện Modal độc lập (`PA_PID`) & Xuất Excel/PDF**:
   - Thêm nút trên panel **`P&ID`** của `PipingRibbon` gọi lệnh `PA_PID`, mở cửa sổ Modal WPF độc lập không yêu cầu bản vẽ CAD đang mở.
   - Bảng Chi tiết trên Modal cho phép chỉnh sửa trực tiếp, lọc theo nhóm/trạng thái/độ tin cậy, đối chiếu chuẩn hóa theo `PMS`/`Catalog` hiện có (bảng Tổng hợp tự tính lại tức thì), và lưu/mở lại tệp phiên `.pid-mto.json` để tái sử dụng không tốn token.
   - **Xuất Excel (`.xlsx`)**: Sinh OpenXML thuần (2 sheet `TongHop_MTO` và `ChiTiet_ThietBi`), không phụ thuộc thư viện ngoài.
   - **Xuất PDF (`.pdf`)**: Dùng `UglyToad.PdfPig.Writer.PdfDocumentBuilder` (đã có sẵn trong repo, giấy phép Apache-2.0, hỗ trợ `netstandard2.0` cho cả `net48` và `net8.0-windows`) nhúng font TrueType hỗ trợ tiếng Việt có dấu, xuất báo cáo MTO dạng bảng gọn nhẹ (không nhúng ảnh nền bản vẽ).

## Các phương án đã cân nhắc

- **Chỉ dùng OCR / `PdfPig` text + LLM văn bản**: Bị loại vì văn bản P&ID chỉ chứa tag và kích thước tuyến, không phân biệt được chủng loại van/phụ kiện chỉ vẽ bằng ký hiệu đồ họa hoặc không có nhãn tên.
- **Thêm `QuestPDF` để xuất PDF**: Bị loại vì ràng buộc giấy phép thương mại theo doanh thu; `PdfPig` `PdfDocumentBuilder` đáp ứng ngay với giấy phép Apache-2.0 và không tăng số gói NuGet của giải pháp.

## Hệ quả

- `PipingAgent.Core` giữ nguyên tính cô lập thuần túy (`System.Text.Json` duy nhất theo `IsolationTests`).
- `PipingAgent.Hosting` tham chiếu `PdfPig 0.1.11` (cùng phiên bản với `PipingAgent.Iso`) để thực hiện cả triage P&ID lẫn xuất báo cáo PDF.
- Khi điểm cuối LLM không hỗ trợ `image_url`, `AgentHost` trả lỗi rõ ràng để người dùng đổi `VisionModel` trong Modal hoặc `PA_AGENTCONFIG`.
