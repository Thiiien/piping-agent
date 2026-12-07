# ADR-0055: Kiến trúc Component Block Tham số Theo PMS, Catalog và Shape Recipe

- **Status:** accepted
- **Ngày:** 2026-12-02

## Bối cảnh

Khi hỗ trợ nhiều **Piping Spec** (`J041`, `S3B1`, `S3H3`, ...) trong `piping-agent`, hệ thống cần giải quyết hai vấn đề:
1. Tránh bùng nổ tổ hợp `Spec × Component × DN × Rating × End Connection` nếu dựng sẵn hàng nghìn Block tĩnh trong thư viện DWG.
2. Khắc phục tình trạng hiện tại: chưa có bộ giải **PMS** cho `Line.Spec`, `AcadBuilder` đang đóng mỗi thực thể thành một block riêng ở tọa độ thế giới, còn `DocumentSession` (3D) lại dựng `Solid3d` thô tách rời với `AcadBuilder`.

## Quyết định

Tách quy trình sinh cấu kiện 3D thành **3 tầng dữ liệu độc lập** chạy qua **một Parametric Component Engine thống nhất trong Core** (dùng chung cho cả `PA_BUILD` toàn tuyến lẫn thao tác vẽ/sửa tương tác của `DocumentSession`):

1. **PMS (`Piping Spec + Component + Size Range` → Quy cách):**
   - Khai báo ngoài code theo dải `minDn..maxDn`, trả về `{ ShapeHint/Subtype, EndConnection, Rating, Schedule, CatalogStandard, Material }` kèm `BranchTable` và bảng ánh xạ dùng chung `Material/Rating → CatalogStandard`.
   - Thứ tự ưu tiên phân giải: `User Override` > `BOM / Drawing Explicit` (giúp chọn đúng dòng khi cùng một Spec/Size cho phép nhiều kiểu như `SW`/`PT`/`RF`) > `PMS Default` > `ConventionProfile` fallback (có cảnh báo, **không chặn vẽ** khi thiếu PMS).
2. **Catalog (`CatalogStandard + Type + Rating/Schedule + DN` → Kích thước `mm`):**
   - Mở rộng schema `PipeCatalog` thêm trường tùy chọn `rating` và `schedule` trực tiếp trên entry (thay vì nhân bản tên Standard giả), giữ tách biệt hoàn toàn **Piping Spec** (`S3B1`, `J041`) với **Catalog Standard** (`ASME B16.5`, `ASME B36.10`, `JIS G 3452`).
3. **Shape Recipe & Reusable `Component Block`:**
   - **Hybrid Shape Recipe**: Giữ các bộ dựng C# hiện có làm `builtin` shape engines cho phụ kiện chuẩn, bổ sung **Declarative JSON Primitive Recipe** (kế thừa từ ADR-0019) cho phụ kiện mở rộng không cần viết code, và giữ **Template Block** cho mã hãng đặc thù.
   - **Local-Origin Block Reuse**: Mọi phụ kiện kích thước cố định được dựng tại gốc địa phương `(0,0,0)` và đóng gói thành **1 `Component Block` (`BlockTableRecord`) tái sử dụng** theo chữ ký hình học (`Shape + Standard + Rating + EndConn + DN`), còn thông tin riêng từng vị trí (`TAG`, `Line`, `Spec`, tọa độ) nằm trên `AttributeReference`/`XData` của `BlockReference`. Các đối tượng biến thiên liên tục (`Pipe` cắt lẻ, co/tê trim đặc biệt) gắn thêm thông số biến thiên vào khóa block.
   - **Chỉnh sửa tại chỗ**: Khi kỹ sư sửa `Spec`/`DN`/tham số của block 3D đã đặt qua công cụ `piping-agent`, hệ thống tái giải `PMS → Catalog` và hoán đổi `Component Block` tại tâm hiện tại, đồng thời kiểm tra và cảnh báo `Port` hở/đâm xuyên/lệch `DN` (chỉ auto-trim ống thẳng kề bên khi cùng `DN` và được bật tùy chọn).

## Các phương án đã cân nhắc

- **Kho thư viện Block tĩnh theo từng Spec**: Bị loại vì bùng nổ số lượng block, khó bảo trì khi thêm Spec hoặc sửa hình học, và trùng lặp dữ liệu kích thước.
- **Native AutoCAD Dynamic Block cho 3D**: Bị loại cho lớp 3D vì `Stretch` không biến đổi tham số từng bộ phận trên ACIS `Solid3d`, `Scale` làm sai tỷ lệ bề dày bích/thành ống, còn `Visibility States` thực chất vẫn phải nhúng sẵn mọi biến thể tĩnh. (Native Dynamic Block nếu dùng chỉ áp dụng cho lớp ký hiệu 2D.)

## Hệ quả

- Cần chuẩn hóa tên gọi trong UI/code (ví dụ `PipeSpecOption` ở `BuildStudioModel` thực chất là `Catalog Standard`, không phải `Piping Spec`).
- Mọi thay đổi hình học 3D sau này phải đi qua Core Parametric Engine dùng chung để đảm bảo `PA_BUILD` và `cad_propose_mutation` / `upgrade_to_3d` sinh ra cùng một cấu trúc `Component Block`, `Port` và `XData`.
