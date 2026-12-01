# ADR-29: Modeless Floating Build Studio Window, Asynchronous Execution, and Auto-Open Workflow

## Status
Accepted

## Context
Trước đây, lệnh `PA_BUILD` sau khi tích hợp hộp thoại `BuildStudioWindow` đã đóng cửa sổ modal ngay lập tức (`win.Close()`) khi người dùng nhấn nút "⚡ Bắt đầu Dựng (Build)" để nhường luồng chính cho hàm `ExecuteStudioBuild` chạy dưới dòng lệnh AutoCAD Command Line.
Sau đó, khi thử nghiệm giữ modal mở, AutoCAD API lại không cho phép mở tab bản vẽ DWG mới lên màn hình đồ họa MDI chừng nào hộp thoại Modal còn đang chặn luồng tin nhắn hệ thống (`Application.ShowModalWindow`).
Hành vi này dẫn đến trải nghiệm người dùng bị đứt gãy:
1. Khi bản vẽ 3D mới được dựng xong và mở ra, modal bị đóng lại, khiến người dùng không thể giữ cửa sổ để tiếp tục kiểm tra danh sách tệp hoặc dựng tiếp các tuyến ống khác.
2. Nếu cửa sổ bị đóng/mở liên tục, người dùng mất thời gian import lại hoặc cấu hình lại tham số.

Mặt khác, trong môi trường AutoCAD .NET:
- Hộp thoại dạng Modal (`ShowModalWindow`) khóa chặt cửa sổ cha AutoCAD, ngăn chặn việc tạo và kích hoạt MDI child frame mới.
- Muốn AutoCAD mở và hiển thị bản vẽ mới trong khi cửa sổ công cụ vẫn mở, cửa sổ bắt buộc phải chuyển sang cơ chế **Modeless Window** (`Application.ShowModelessWindow`).
- Trong chế độ Modeless, lệnh CAD kết thúc ngay sau khi hiển thị cửa sổ, nên `CommandContext.Transaction` ban đầu sẽ bị đóng. Các tác vụ can thiệp CAD sau đó phải tự mở giao dịch và khóa tài liệu (`doc.LockDocument()`) độc lập trên luồng chính.

## Decision
1. **Chuyển đổi sang Cửa sổ Nổi Không Chặn (Modeless Floating Studio Window)**:
   - Sử dụng `Autodesk.AutoCAD.ApplicationServices.Application.ShowModelessWindow(win)`.
   - Cửa sổ luôn nổi trên không gian làm việc của AutoCAD, không khóa chuột/bàn phím của AutoCAD.
   - Khi bấm **⚡ Bắt đầu Dựng (Build)**, cửa sổ **KHÔNG BAO GIỜ tự đóng**.
   - Khi hoàn tất, bản vẽ DWG 3D mới được tự động mở lên tab mới trong AutoCAD (`DocumentCollectionExtension.Open`) với góc nhìn SW Isometric và Shaded, trong khi cửa sổ Studio vẫn mở nguyên vẹn bên cạnh.
   - Cửa sổ chỉ đóng khi người dùng chủ động nhấn nút "Đóng" hoặc dấu `X`.

2. **Bảo vệ Đơn Phiên (Single-Instance Studio Window Guard)**:
   - Duy trì biến tĩnh `_currentStudioWindow`. Khi người dùng gõ lại lệnh `PA_BUILD` hoặc bấm nút trên Ribbon, hệ thống khôi phục và đưa cửa sổ Studio hiện hữu lên phía trước (`Activate()`) thay vì mở thêm cửa sổ trùng lặp.

3. **Mở Nhanh Từng Tệp (Per-file Quick Open Action)**:
   - Cho phép người dùng nhấp đúp (Double-Click) vào bất kỳ dòng tệp nào trong danh sách đã có trạng thái `✓ Hoàn tất` để lập tức mở bản vẽ 3D tương ứng lên màn hình AutoCAD mà không cần đóng Studio.

4. **Kiến trúc Bất đồng bộ 2 tầng (Two-Tier Asynchronous Architecture)**:
   - **Tầng 1 - CPU-bound Analysis (Background Thread)**: Tác vụ đọc tệp (`PdfPig`, `ACadSharp`), bóc tách text, OCR, nhận diện hình học đẳng cự (`IsoPipeline.Run`) và ghép nối tuyến liên tục (`IsoStitcher`) được thực thi trên luồng nền (`Task.Run`). Báo cáo tiến độ về UI thông qua `IProgress<(double, string)>`.
   - **Tầng 2 - CAD/ACIS Generation & MDI Open**: Quá trình tạo Database DWG 3D và mở tài liệu được điều phối an toàn trên luồng AutoCAD.

## Consequences
- **Ưu điểm**:
  - Người dùng có trải nghiệm làm việc song song hoàn hảo: vừa thấy bản vẽ 3D mở ra trong AutoCAD, vừa giữ nguyên giao diện Studio để kiểm tra số liệu.
  - Không bao giờ bị hiện tượng mở trùng nhiều cửa sổ.
  - Tương tác mở nhanh từng bản vẽ theo nhu cầu chỉ bằng một cú nhấp đúp chuột.
- **Thách thức**:
  - Cần lấy ngữ cảnh `MdiActiveDocument` động và tự quản lý `LockDocument()` + `Transaction` cho các thao tác can thiệp trực tiếp vào bản vẽ hiện hành.
