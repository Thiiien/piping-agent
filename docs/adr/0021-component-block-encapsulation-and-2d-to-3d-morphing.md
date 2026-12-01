# ADR-21: Component Block Encapsulation and Contextual 2D-to-3D Morphing (Đóng gói Block Cấu kiện và Chuyển đổi 2D sang 3D Ngữ cảnh)

## Bối cảnh và Thách thức

Trước đây, khi AI Agent vẽ các cấu kiện đường ống 2D (mặt bích `add_flange`, van `add_valve`, cút `add_elbow`, tê `add_tee`), hệ thống sinh trực tiếp các nét vẽ cơ bản rời rạc (`Line`, `Polyline`, `Arc`, `DBText`) vào không gian mô hình (`ModelSpace`). Điều này gây ra 3 hệ quả tiêu cực nghiêm trọng:
1. **Mất tính nguyên khối trên AutoCAD**: Khi kỹ sư nhấp chuột vào van hoặc bích trên bản vẽ, chỉ 1 nét cạnh tam giác hoặc 1 đoạn thẳng được chọn; không thể chọn, di chuyển hoặc kiểm tra toàn bộ cấu kiện như một thực thể thống nhất.
2. **AI không xác định được danh tính đối tượng**: Các công cụ khảo sát bản vẽ (`drawing_sample_entities`, `drawing_query_near`) nhìn thấy 5-6 thực thể rời rạc không liên kết với nhau. AI không có `Handle` đại diện duy nhất cho phụ kiện.
3. **Thất bại khi chuyển đổi 2D sang 3D**: Khi kỹ sư yêu cầu: *"hãy chuyển đối tượng đó từ 2D thành 3D"*, AI không biết "đối tượng đó" gồm những nét vẽ nào trong hàng ngàn nét vẽ trên bản vẽ, dẫn đến việc không thể xác định đối tượng cần biến đổi.

## Quyết định Thiết kế (Decisions)

### 1. Đóng gói Cấu kiện thành một Thực thể Block Duy nhất (Component Block Encapsulation)
- Khi vẽ bất kỳ cấu kiện 2D nào (bích, van, cút, tê, v.v.), hệ thống **không** xuất các nét vẽ rời vào `ModelSpace`.
- Thay vào đó, hệ thống tạo hoặc tái sử dụng một Khối chuẩn ([Component Block](../../GLOSSARY.md)) trong `BlockTable` (ví dụ: `PA_2D_VALVE_GATE_DN100_150#`, `PA_2D_FLG_WN_DN100_150#`, `PA_2D_ELL90LR_DN100`, `PA_2D_TEE_DN100`).
- Toàn bộ hình học cấu kiện được định nghĩa bên trong `BlockTableRecord` tương ứng với điểm gốc chuẩn `(0, 0, 0)`.
- Trên không gian mô hình, chỉ chèn đúng **MỘT THỰC THỂ DUY NHẤT (`BlockReference`)** tại vị trí tọa độ và góc xoay mong muốn.

### 2. Gắn Siêu Dữ Liệu Kỹ thuật Trực tiếp (Component Metadata Tagging)
- Mỗi `BlockReference` được gắn XData chuẩn `PIPING_AGENT` với đầy đủ siêu dữ liệu kỹ thuật:
  - `COMPONENT_KIND`: `VALVE`, `FLANGE`, `ELBOW`, `TEE`, `PIPE`, `COMPONENT`.
  - `SUBTYPE`: `VALVE_GATE`, `FLG_WN`, `ELL90LR`, v.v.
  - `DN`: Kích thước danh định (ví dụ `100`).
  - `STANDARD`: Tiêu chuẩn kỹ thuật (ví dụ `ASME-B16.10`, `ASME-B16.5`).
  - `RATING`: Cấp áp lực (ví dụ `150#`, `300#`).
  - `DIMENSION_MODE`: `2D` hoặc `3D`.
- Giúp AI Agent khi gọi `drawing_sample_entities` hoặc `drawing_query_near` đọc được đầy đủ thông số cấu kiện qua một `Handle` duy nhất.

### 3. Cơ chế Chuyển đổi Ngữ cảnh 2D sang 3D (Contextual 2D-to-3D Morphing)
- Hỗ trợ thao tác đột biến `upgrade_to_3d` trong `cad_propose_mutation`:
  1. **Định vị đối tượng mục tiêu**: Lấy đối tượng đang được chọn (`Selection`) trên AutoCAD bởi người dùng, hoặc tìm Block cấu kiện có `Handle` / vị trí gần nhất với yêu cầu.
  2. **Trích xuất thông số gốc**: Đọc tọa độ chèn (`Position`), góc xoay (`Rotation`), và siêu dữ liệu kỹ thuật từ Block 2D.
  3. **Biến đổi hình học (Morphing)**: Xóa `BlockReference` 2D cũ và dựng khối rắn 3D `Solid3d` tương ứng tại đúng vị trí và hướng tuyến, đảm bảo cổng nối ([Port](../../GLOSSARY.md#L39-L42)) tiếp giáp chính xác 100%.
  4. **Tự động chuyển chế độ hiển thị**: Chuyển khung nhìn sang trục đo SW Isometric và Shaded visual style để kỹ sư quan sát ngay đối tượng 3D vừa nâng cấp.

## Hệ quả & Lợi ích
- **Trải nghiệm CAD chuyên nghiệp**: Bản vẽ sạch sẽ, tuân thủ nghiêm ngặt quy ước thiết kế Block công nghiệp.
- **Tương tác AI chính xác**: AI nhận biết và thao tác trên từng phụ kiện với độ tin cậy tuyệt đối, hỗ trợ hoàn hảo chu trình phát triển bản vẽ từ ý tưởng 2D sang mô hình 3D Solid.
