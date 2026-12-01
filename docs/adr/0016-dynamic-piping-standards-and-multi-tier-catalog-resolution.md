# Dynamic Piping Standards and Multi-Tier Catalog Resolution (Hệ thống Tiêu chuẩn Đường ống Động và Phân giải Danh mục 3 Tầng)

## Bối cảnh và Quyết định

Trong các dự án kỹ thuật công nghiệp thực tế, quy chuẩn thiết kế đường ống không bao giờ cố định ở một tiêu chuẩn duy nhất:
- Các dự án dầu khí / hóa chất Bắc Mỹ hoặc liên doanh quốc tế thường áp dụng hệ tiêu chuẩn Mỹ **ASME / ANSI** (ASME B36.10M, B16.9, B16.5, B16.11).
- Các dự án châu Âu hoặc dự án hợp tác với EU áp dụng hệ tiêu chuẩn **DIN / EN** (EN 10220, EN 1092-1, EN 10253).
- Các dự án tại châu Á hoặc vốn đầu tư Nhật Bản áp dụng hệ tiêu chuẩn **JIS** (JIS G3452, JIS G3454, JIS B2220).
- Mỗi nhà máy hoặc chủ đầu tư (như NSRP, BSR, PV GAS, VinFast) còn ban hành các **Piping Specification Classes (Piping Specs)** riêng biệt (ví dụ `150# CS`, `300# SS`, `Spec A1A`).

Trước đây, `PipingAgent` chỉ nạp danh mục tĩnh từ một thư mục duy nhất và hàm tính toán bán kính ống trong `DocumentSession.cs` bị đóng cứng (hardcoded switch-case) theo kích thước ASME. Để đáp ứng tính linh hoạt và mở rộng cho mọi công trình, chúng tôi quyết định triển khai kiến trúc **Tiêu chuẩn Đường ống Động (Dynamic Piping Standards Engine)** theo các trụ cột sau:

1. **Khám phá Danh mục Tiêu chuẩn 3 Tầng Kế thừa (3-Tier Catalog Discovery)**:
   - Thay thế việc nạp một thư mục đơn lập bằng mô hình 3 tầng kế thừa:
     1. **Tầng 1 (Builtin Standard)**: Thư viện tiêu chuẩn gốc quốc tế đi kèm plugin (`Contents/catalog/`: ASME B36.10M, B16.9, B16.10, B16.5, EN 10220, JIS G3452).
     2. **Tầng 2 (Company Standard)**: Danh mục dùng chung toàn công ty được chia sẻ qua `%LOCALAPPDATA%\PipingAgent\catalogs\`.
     3. **Tầng 3 (Project / Drawing Spec)**: Danh mục riêng của dự án nằm tại `<thư_mục_bản_vẽ>\catalogs\` hoặc tệp quy cách đường ống dự án.
   - Các danh mục ở tầng sau tự động ghi đè hoặc bổ sung vào tầng trước theo mã tiêu chuẩn (`Standard`), cho phép kỹ sư mở rộng danh mục chỉ bằng cách thả tệp JSON mà không cần biên dịch lại mã nguồn.

2. **Phân giải Tiêu chuẩn Động theo Ngữ cảnh (Context-Aware Standard Binding)**:
   - Khi Agent thực hiện tra cứu hoặc can thiệp bản vẽ, tiêu chuẩn được phân giải linh hoạt theo thứ tự ưu tiên:
     1. **Chỉ định trực tiếp**: Khai báo rõ ràng trong câu lệnh người dùng hoặc tham số công cụ `standard`/`spec` (ví dụ: `DIN-EN`, `JIS`, `ASME-B16.5`).
     2. **Hồ sơ Quy ước Dự án**: Giá trị cấu hình trong `ConventionProfile.PipeStandard` hoặc `ConventionProfile.PipingSpec` gắn với bản vẽ đang mở.
     3. **Mặc định Thông minh**: Dự phòng tự động về `ASME-B36.10M` khi bản vẽ chưa có hồ sơ quy ước.

3. **Loại bỏ Hoàn toàn Mã Đóng cứng Hình học (De-hardcoding Geometry Generator)**:
   - Xóa bỏ switch-case cố định kích thước trong `DocumentSession.cs`.
   - Mọi kích thước hình học (đường kính ngoài $OD$, độ dày, chiều dài phụ kiện $L$, $C$, kích thước mặt bích $Y$, $O$) được truy vấn động từ `PipeCatalog.PipeOd(activeStandard, dn)` của tiêu chuẩn đang kích hoạt.
   - Cơ chế fallback thông minh công thức xấp xỉ chỉ kích hoạt khi tiêu chuẩn chưa có cỡ danh định tương ứng.

## Các lựa chọn đã bị bác bỏ

- **Bác bỏ việc Hardcode thêm các bảng DIN/JIS bằng câu lệnh if/else trong C#**: Gây phình to mã nguồn, khó bảo trì và không thể hỗ trợ các quy cách đường ống nội bộ (in-house specs) của từng nhà máy.
- **Bác bỏ việc bắt kỹ sư phải cấu hình tiêu chuẩn thủ công mỗi khi mở CAD**: Gây ma sát người dùng; thay vào đó, hệ thống tự động suy diễn tiêu chuẩn qua Hồ sơ quy ước (ConventionProfile) và ngữ cảnh hội thoại.
