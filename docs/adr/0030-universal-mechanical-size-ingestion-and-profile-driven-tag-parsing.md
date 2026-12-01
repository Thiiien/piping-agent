# ADR-0030: Universal Mechanical Size Ingestion and Profile-Driven Tag Resolution (Bóc tách Kích thước Phổ quát và Phân giải Nhãn Tuyến theo Hồ sơ Quy ước)

## Bối cảnh và Quyết định

Trong quá trình triển khai thực tế trên các tập tệp bản vẽ Isometric công nghiệp (ví dụ tệp `0.5_T-AIR-001-S3H3-N_SH1-Model.pdf`), hệ thống bóc tách gặp các vấn đề lớn khi người dùng nhập bản vẽ của các nhà thầu khác nhau:
1. **Phụ thuộc cứng vào Regex Line Tag (Hardcoded Regex Antipattern)**: Logic nhận diện số hiệu tuyến và cỡ ống trước đây viết cứng theo một vài mẫu chuỗi cố định (như `^\d+-[A-Z]+-\d+-\d+\"-`), không nhận dạng được các số hiệu tuyến có tiền tố kích thước phân số (`1/2"T-AIR...`) hoặc thập phân (`0.5_T-AIR...`), dẫn đến kích thước danh định bị xác định sai thành `DN = 0`.
2. **Triệt tiêu mô hình do thiếu thông số đường kính (Empty Model Skipping)**: Khi `DN = 0` hoặc danh mục catalog chưa nạp, `BuildPlan` bỏ qua toàn bộ đoạn ống và phụ kiện với lý do `không có đường kính ngoài (DN0)` hoặc `thiếu kích thước danh mục`, khiến mô hình DWG xuất ra rỗng hoàn toàn dù đồ thị hình học ống đã nhận diện được 100%.
3. **Cỡ dự phòng giao diện không lan truyền tới IR (UI Default DN Disconnect)**: Khi người dùng cài đặt ô "Cỡ DN dự phòng" trên giao diện Studio, giá trị chỉ được gán vào trường kết quả hiển thị nhưng không lan truyền xuống danh sách đoạn chạy (`Model.Runs`) và không kích hoạt lại quy trình tính toán hình học `Complete`, khiến mô hình 3D bên dưới vẫn giữ nguyên trạng thái thiếu kích thước.

Để bảo đảm mọi bản vẽ từ mọi nhà thầu khác nhau đều tự động dựng được ra 3D mà không bao giờ phải viết thêm mã Regex hay sửa code C#, chúng tôi quyết định chuẩn hóa kiến trúc 3 tầng:

### 1. Bộ bóc tách kích thước cơ khí phổ quát (Universal Mechanical Size Ingestion)
- Bổ sung hàm `NominalSize.ExtractDn(text)` trong tầng Catalog Lõi:
  - Tự động quét và quy đổi mọi dạng biểu diễn kích thước ống công nghiệp:
    - Phân số inch: `1/8"`, `1/4"`, `1/2"`, `3/4"`, `1-1/4"`, `1-1/2"`, `2-1/2"` v.v.
    - Số thập phân inch: `0.5"`, `0.5_`, `0.75"`, `1.5"`, `2.5"` v.v.
    - Số nguyên inch: `1"`, `2"`, `3"`, `4"`, `6"`, `8"`, `10"` v.v.
    - Ký hiệu hệ mét: `15A`, `20A`, `25A`, `50A`, `DN15`, `DN25`, `DN-50` v.v.
  - Quét đa tầng theo thứ tự ưu tiên: Nhãn số hiệu tuyến -> Ký hiệu cỡ trên ống -> Bảng vật tư BOM/Callout -> Toàn bộ văn bản bản vẽ -> Tên tệp nguồn.

### 2. Phân giải nhãn theo Hồ sơ Quy ước (Profile-Driven Tag Resolution)
- Tuân thủ nguyên tắc FR-PRF-01: Tách rời hoàn toàn Logic (Code) và Quy ước nhà thầu (Config).
- `IsoGraph` và `IsoPipeline` ưu tiên quét số hiệu tuyến dựa trên danh sách `TagPatterns` cấu hình trong tệp `ConventionProfile` (`profiles/*.json`). Khi người dùng có dự án mới với quy ước đặc thù, chỉ cần cấu hình mẫu nhãn JSON mà không cần biên dịch lại mã nguồn.

### 3. Cơ chế dự phòng khi thiếu Catalog (Zero-Catalog Fallback & Model Propagation)
- **Đường kính ngoài**: `ElevationResolver.OuterDiameter` tự động dự phòng sang bảng tra chuẩn quốc tế [ComponentDims.PipeOd(dn)](file:///C:/Users/pvthien/source/piping-agent/src/PipingAgent.Core/Catalog/ComponentDims.cs) khi catalog bị thiếu hoặc không tìm thấy tiêu chuẩn.
- **Kích thước phụ kiện co/tê**: `GraphBuilder.ApplyElbow` và `ApplyTee` tự động áp dụng tỷ lệ tiêu chuẩn công nghiệp ASME B16.9 ($R_{90} = 1.5 \times DN$, $C = M = 1.5 \times DN$) khi không có catalog, loại bỏ hoàn toàn tình trạng co/tê bị bỏ qua (`Skipped`).
- **Lan truyền cỡ dự phòng (Default DN Propagation)**: Trong `AcadBuildStudioHost`, khi bản vẽ bị mất chữ hoàn toàn, giá trị `DefaultDn` trên Studio tự động được gán vào toàn bộ các đoạn chạy `Run.Dn` và gọi tái tính toán `IsoPipeline.Complete`, bảo đảm 100% bản vẽ đều sinh ra 3D Solid hoàn chỉnh.

## Các lựa chọn đã bị bác bỏ

- **Bác bỏ việc bổ sung Regex thủ công theo từng tên tệp**: Vi phạm tính tổng quát của hệ thống, gây gánh nặng bảo trì và làm phần mềm trở nên giòn (brittle) trước các định dạng bản vẽ mới.
- **Bác bỏ việc dừng tiến trình dựng khi thiếu kích thước danh mục chi tiết**: Bản vẽ Isometric thường phục vụ việc dựng mô hình không gian tổng thể và kiểm tra va chạm sơ bộ; việc áp dụng kích thước phụ kiện chuẩn theo tỷ lệ công nghiệp bảo đảm trải nghiệm thông suốt cho kỹ sư.
