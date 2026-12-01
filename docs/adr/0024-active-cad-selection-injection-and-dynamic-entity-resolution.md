# ADR-24: Active CAD Selection Injection and Dynamic Entity Resolution (Tiêm Tự Động Tập Chọn CAD và Phân Giải Thực Thể Đang Chọn)

## Bối cảnh và Thách thức

Khi kỹ sư tương tác với Piping AI Assistant trong bảng chat AutoCAD (ví dụ: click chọn một đoạn ống trên màn hình đồ họa rồi gõ: *"Hãy vẽ thêm cho tôi một bộ gate valve và flange ở đoạn pipe tôi đang chọn"*):
1. **Mù thông tin tập chọn (Selection Blindness)**: Hệ thống trước đây không truyền thông tin đối tượng đang chọn (`doc.Editor.SelectImplied()`) vào ngữ cảnh phiên hội thoại. Agent hoàn toàn không biết người dùng đang chọn đối tượng nào, ở tọa độ nào, layer nào hay kích thước DN bao nhiêu.
2. **Gọi công cụ rỗng & Lỗi logic**: Khi chưa biết tọa độ để vẽ, Agent ở Bước 1 phát sinh lệnh gọi `cad_propose_mutation` với `operations: []` (danh sách rỗng) dẫn đến công cụ trả về lỗi: *"Danh sách 'operations' không được rỗng"*.
3. **Vòng lặp dò tìm layer vô ích (Max Steps Exhaustion)**: Khi gặp lỗi và không có công cụ lấy tập chọn, Agent cố gắng gọi `drawing_sample_entities` qua hàng loạt layer (`PORT`, `PIPE`, `FLANGE`...) để mò mẫm handle. Sau 20 bước (`max_steps`) và hơn 50 lượt gọi công cụ (mất gần 1 phút), phiên làm việc bị ngắt cưỡng bức mà không thực thi được yêu cầu vẽ, gây treo giao diện và ức chế cho người dùng.

## Quyết định Thiết kế (Decisions)

### 1. Tiêm Tự Động Tập Chọn Vào Ngữ Cảnh Phiên (`Active Selection Injection`)
- Trong `PanelHost.cs`, ngay trước khi chuyển giao tác vụ sang luồng nền (`Task.Run`), trên luồng chính AutoCAD:
  - Gọi `doc.Editor.SelectImplied()` để kiểm tra xem kỹ sư có đang chọn đối tượng nào trên màn hình không.
  - Nếu có đối tượng được chọn:
    - Mở giao dịch đọc nhanh trên Database của tài liệu.
    - Trích xuất toàn bộ đặc tính kỹ thuật: Handle, Layer, loại thực thể (`Solid3d`, `Line`, `BlockReference`...), tọa độ tâm ($X, Y, Z$), điểm đầu mút (StartPoint, EndPoint), kích thước hình học Bounding Box và kích thước danh định DN (suy luận từ đường kính hoặc tên layer).
    - Định dạng thành một khối thông tin rõ ràng và nạp thẳng vào `sessionContext`:
      ```
      [ĐỐI TƯỢNG ĐANG CHỌN TRÊN AUTOCAD]: Người dùng đang chọn 1 đối tượng:
      - Handle: 'B2', Layer: 'PA-3E204-1-250A-SUS-PIPE', Loại: 3DSOLID (Đoạn ống thẳng DN250)
      - Tọa độ tâm: X=0.0, Y=15316.2, Z=0.0
      - Điểm đầu: X=0.0, Y=11633.2, Z=0.0 -> Điểm cuối: X=0.0, Y=18999.2, Z=0.0 (Chiều dài: 7366mm theo trục Y)
      ```
  - Đồng thời chuyển đổi các đối tượng này thành `SourceEntity` và nạp vào `toolContext.SelectedEntities`.

### 2. Bổ Sung Công Cụ MCP `drawing_get_selection`
- Trong `ReadOnlyTools.cs`, đăng ký thêm công cụ MCP cấp ReadOnly:
  - Tên: `drawing_get_selection`
  - Mô tả: *"Lấy danh sách các đối tượng hiện đang được người dùng bấm chọn (grips/highlight) trên màn hình đồ họa AutoCAD. Trả về handle, loại đối tượng, layer, tọa độ tâm và bounding box. Dùng khi người dùng yêu cầu thao tác trên 'đối tượng tôi đang chọn'."*
  - Cho phép Agent chủ động kiểm tra lại tập chọn bất kỳ lúc nào trong quá trình suy luận.

### 3. Quy Tắc Phòng Vệ Trong System Prompt & ActionTools
- Trong `AgentLoop.cs`:
  - Hướng dẫn rõ ràng: Khi người dùng nhắc đến "đối tượng tôi đang chọn", Agent **phải** đọc ngay phần `[ĐỐI TƯỢNG ĐANG CHỌN TRÊN AUTOCAD]` trong ngữ cảnh hoặc gọi `drawing_get_selection`.
  - Lấy tọa độ tâm/điểm nối của đối tượng đó để tính toán vị trí chèn van + bích.
  - Cấm tuyệt đối việc gọi `cad_propose_mutation` với `operations: []` hoặc gọi lặp `drawing_sample_entities` qua các layer khi đã có tập chọn.
- Trong `ActionTools.cs`:
  - Khi `operations` rỗng, trả về thông báo lỗi hướng dẫn cụ thể thay vì chỉ báo lỗi chung chung:
    *"Danh sách 'operations' không được rỗng. Nếu bạn cần xác định vị trí đối tượng người dùng đang chọn, hãy kiểm tra ngữ cảnh '[ĐỐI TƯỢNG ĐANG CHỌN TRÊN AUTOCAD]' hoặc gọi 'drawing_get_selection'."*

## Hệ quả & Lợi ích

- **Phản hồi tức thì trong 1-2 bước**: Agent biết ngay tọa độ, kích thước và layer của đoạn ống đang chọn ngay ở Bước 1, phát sinh ngay lệnh vẽ van và bích chính xác.
- **Triệt tiêu 100% lỗi vòng lặp `max_steps`**: Không còn tình trạng Agent gọi 50+ tool calls vô ích để mò mẫm layer.
- **Trải nghiệm tương tác trực quan tự nhiên**: Kỹ sư chỉ cần click chọn 1 đoạn ống trên CAD và ra lệnh *"gắn van và bích vào đây"*, hệ thống sẽ tự động bắt điểm và kết nối hoàn hảo.
