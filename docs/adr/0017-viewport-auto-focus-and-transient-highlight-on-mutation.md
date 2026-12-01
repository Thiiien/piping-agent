# Viewport Auto-Focus and Native Selection on Mutation (Tự động Định vị và Chọn Đối tượng dạng Select sau Can thiệp)

## Bối cảnh và Quyết định

Trong quy trình can thiệp bản vẽ CAD thông qua trợ lý AI (`PA_ASK`, Panel hội thoại hoặc công cụ MCP), sau khi Agent thực thi thành công việc tạo mới hoặc chỉnh sửa các thực thể hình học (như vẽ ống `add_pipe`, sửa text, đổi layer, thêm mây sửa đổi):
- Trước đây, hệ thống gọi `Highlight.Clear()` và chỉ trả về thông báo văn bản trong cửa sổ hội thoại.
- Ban đầu, hệ thống thử nghiệm đồ họa tạm (`TransientManager.AddTransient`), nhưng đồ họa tạm không phải là trạng thái chọn tự nhiên của AutoCAD, khiến người dùng không thể nhấn phím `Esc` để hủy tô sáng như thói quen thao tác CAD hàng ngày. Đồng thời, việc thêm lề đệm 35% làm khung nhìn không phóng sát vào đối tượng.

Để đáp ứng chính xác thói quen sử dụng của kỹ sư AutoCAD, chúng tôi chuẩn hóa hành vi **Tự động Định vị và Chọn Đối tượng dạng Select (Auto-Focus & Native Selection on Commit)** theo các nguyên tắc sau:

1. **Tô sáng Đối tượng dạng Chọn Tự nhiên (Native Implied/PickFirst Selection)**:
   - Ngay sau khi transaction can thiệp được commit thành công, tất cả các thực thể mới tạo (`createdEntities`) và thực thể bị sửa đổi (`modifiedEntities`) được đưa vào tập chọn ngầm của AutoCAD thông qua `Editor.SetImpliedSelection(objectIds)`.
   - Đối tượng hiển thị đầy đủ điểm kẹp (Grip Points) và viền tô sáng chọn lựa theo đúng giao diện chuẩn của AutoCAD.
   - **Hủy chọn tự nhiên bằng phím ESC**: Khi kỹ sư nhấn phím `Esc` trong không gian AutoCAD, AutoCAD sẽ tự động giải phóng tập chọn và hủy trạng thái highlight ngay lập tức.
   - Kỹ sư cũng có thể thực hiện ngay các lệnh CAD tiếp theo (như `MOVE`, `COPY`, `PROPERTIES`) trên chính các đối tượng vừa được AI tạo/sửa mà không cần click chọn lại.

2. **Phóng Khung nhìn Trực tiếp Sát Đối tượng (Tight Viewport Zoom)**:
   - Tọa độ hộp bao (`BoundingBox`) của tập thực thể can thiệp được tính toán từ `GeometricExtents`.
   - Khung nhìn AutoCAD được tự động chuyển tâm và phóng tỷ lệ tới đúng kích thước thực của đối tượng thông qua `HighlightService.ZoomTo(...)` mà **không dùng lề đệm (Zero Margin)**.
   - Giữ nguyên góc nhìn và phép chiếu hiện hành (2D Top hoặc 3D Iso).

3. **Phản hồi Đồng bộ trên Giao diện Trò chuyện**:
   - Tin nhắn hoàn tất của AI xác nhận rõ ràng: *"🎯 Đã zoom vào đối tượng và chọn (Select) trên AutoCAD (bấm ESC để bỏ chọn)"* kèm handle và thông số hình học.

## Các lựa chọn đã bị bác bỏ

- **Bác bỏ việc dùng Transient Graphic Overlay**: Đồ họa tạm không thể hủy bỏ bằng phím `Esc` thông thường của AutoCAD, gây cản trở và khó chịu cho kỹ sư khi muốn đưa bản vẽ về trạng thái bình thường.
- **Bác bỏ việc thêm lề đệm quan sát (Focus Margin Padding)**: Kỹ sư muốn zoom thẳng và sát vào đối tượng vừa tạo để kiểm tra chi tiết kích thước ngay lập tức.
