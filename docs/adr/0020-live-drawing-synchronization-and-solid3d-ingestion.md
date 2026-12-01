# ADR-20: Live Drawing Synchronization and Solid3d Ingestion (Đồng bộ hóa Bản vẽ Thời gian Thực và Nhận nạp Thực thể Solid3d)

## Bối cảnh và Thách thức

Trong quá trình tương tác thực tế giữa kỹ sư và AI Agent qua lệnh `PA_ASK`, cửa sổ Chat (`ChatWindow`) hoặc giao thức MCP (`LiveCadBridgeServer`), phát sinh vấn đề nghiêm trọng:
1. **Bộ đệm thực thể bị đóng băng (Stale Entity Cache)**:
   - Khi một bản vẽ mới hoặc bản vẽ trống (`Drawing1.dwg`) được nạp, hệ thống chỉ quét bản vẽ đúng 1 lần khi `session.LastEntities == null`.
   - Kết quả quét ban đầu trả về danh sách 0 thực thể. Sau đó, khi kỹ sư hoặc AI Agent thực hiện lệnh vẽ (thêm đường ống, mặt bích, van 3D, ghi chú văn bản), bộ nhớ đệm `session.LastEntities` không được cập nhật.
   - Khi kỹ sư hỏi tiếp: *"Bản vẽ hiện tại có đối tượng nào không?"* hoặc yêu cầu *"vẽ tiếp từ van này"*, công cụ `drawing_get_summary` đọc từ bộ đệm cũ và kết luận bản vẽ trống (`entityCount = 0`), khiến AI không thể tiếp tục công việc.
2. **Bỏ sót thực thể 3D Solid (`Solid3d`)**:
   - Bộ đọc bản vẽ AutoCAD (`AcadDrawingReader.cs`) trước đây chỉ xử lý các thực thể hình học 2D (`Line`, `Polyline`, `Arc`, `Circle`, `DBText`, `MText`, `Insert`, `Solid` 2D).
   - Thực thể ACIS `Solid3d` bị rơi vào nhánh `default: SourceKind.Other`, không được trích xuất hộp bao 3D (`GeometricExtents`), điểm tâm (`Center`), dẫn đến AI và hệ thống nhận diện không biết sự tồn tại của các khối 3D trên bản vẽ.

## Quyết định Thiết kế (Decisions)

### 1. Đồng bộ hóa Bản vẽ Thời gian Thực (Live Drawing Synchronization)
- **Phương thức `session.RefreshEntities(bool runPipeline = false)`**: Bổ sung hàm làm mới đồng bộ vào `DocumentSession`. Hàm này tự động mở giao dịch đọc trên luồng an toàn, nạp lại toàn bộ thực thể qua `AcadDrawingReader`, tính toán lại bản tóm tắt và cập nhật `session.LastEntities`.
- **Tự động làm mới sau khi Đột biến (`ApplyProposal`)**: Ngay sau khi một đề xuất can thiệp bản vẽ hoàn tất việc tạo hoặc sửa thực thể (`tr.Commit()`), hệ thống tự động kích hoạt `RefreshEntities` để bộ đệm phiên lập tức phản ánh đúng các đối tượng vừa sinh ra.
- **Tự động làm mới trước mỗi lượt Chat & MCP Call**: Trong `PanelHost.RunAgent` và `LiveCadBridgeServer.ExecuteTool`, hệ thống luôn đảm bảo đồng bộ hóa bản vẽ hiện tại trước khi cung cấp `ToolContext` cho AI Agent.

### 2. Nhận nạp Toàn diện Thực thể Solid3d (Solid3d Ingestion)
- Bổ sung nhánh xử lý `case Solid3d solid3d:` trong `AcadDrawingReader.ConvertOne`:
  - Trích xuất hộp bao hình học 3D (`GeometricExtents`), tính toán tọa độ hộp bao phẳng 2D `Bounds` và tọa độ 3D đầy đủ (`e.Points`).
  - Tính toán điểm trọng tâm 3D (`Center = (MinPoint + MaxPoint) / 2`).
  - Gán `e.Kind = SourceKind.Solid;` và `e.NativeType = "3DSOLID";`.
- Cho phép các công cụ không gian (`drawing_query_near`, `drawing_sample_entities`, `drawing_get_summary`) nhận diện chính xác các khối 3D trên bản vẽ.

### 3. Liên kết Nhãn Chú thích và Bắt điểm Cổng (Port Snapping for Pipeline Continuation)
- Khi trên bản vẽ có khối van 3D hoặc phụ kiện kèm dòng chữ định danh (ví dụ `VAL-001 Cl.150# ASME-B16.10 (F-F=229mm)`):
  - AI sử dụng `drawing_query_near` để liên kết nhãn với khối van tương ứng.
  - Từ kích thước chiều dài lắp ghép ($F-F$) và đường kính ($DN$), AI xác định vị trí 2 cổng nối ([Port](../../GLOSSARY.md#L39-L42)) ở hai đầu bích.
  - Khi người dùng yêu cầu *"vẽ tiếp từ van này"*, AI tự động lấy tọa độ của cổng nối để bắt đầu đoạn ống mới (`add_pipe`), đảm bảo mạch ống liên tục, khít chuẩn 100% không bị hở mạch hay đè thân van.

## Hệ quả & Lợi ích
- **Loại bỏ hoàn toàn lỗi Stale Cache**: AI Agent luôn phản ứng chính xác với mọi thay đổi trên bản vẽ AutoCAD theo thời gian thực.
- **Hỗ trợ đầy đủ môi trường hỗn hợp 2D và 3D**: AI có thể đọc, hiểu và tiếp tục vẽ trên cả bản vẽ 2D lẫn mô hình 3D Solid đã có sẵn.
