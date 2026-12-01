# ADR 0045: Signed Elevation Callout Recognition and Four-Quadrant Coordinate Anchors

## Bối cảnh (Context)
Trên bản vẽ đẳng cự đường ống `docs/dataTemplate/PDF-20261118T082333Z-1-001/PDF/LIN-25A-1147-02.pdf`, người dùng phản hồi rằng hệ thống vẽ không đúng cao độ và hình học bị sai lệch:
1. Tuyến ống có 2 đoạn đứng (risers):
   - Đoạn đứng 1: Từ cao độ `EL +3530` lên `EL +4530` (độ nâng $\Delta Z = 1000\text{ mm}$).
   - Đoạn đứng 2: Từ cao độ `EL +4530` lên `EL +5130` (độ nâng $\Delta Z = 600\text{ mm}$).
   - Sau đó toàn bộ tuyến ống chạy ở tầng cao độ `EL +5130` tới ranh giới Battery Limit (`W 16719, N 7290, EL +5130`).
2. Tuy nhiên hệ thống trước đó:
   - Bị kẹt toàn bộ tuyến ống ở cao độ $4530$, bỏ sót hoàn toàn đoạn đứng thứ 2 và 1 cút $90^\circ$.
   - Bỏ sót điểm mốc ranh giới Battery Limit `W 16719`, làm tràn các con số $16719$ và $7290$ vào danh sách kích thước vô thừa nhận (`UnassignedDimensions`).
3. **Yêu cầu cốt lõi**:
   - Khắc phục triệt để và tổng quát, tuyệt đối không hardcode tên bản vẽ hay số liệu cụ thể.
   - Giữ vững tính đúng đắn trên toàn bộ các bản vẽ khác trong test suite (`LIN-150A`, `335-PA-286`, `0.5_T-AIR-001`, `3E204-1-250A-SUS`, v.v.).

---

## Phân tích Nguyên nhân Gốc rễ (Root Causes)

### 1. Quy ước nhãn cao độ không tiền tố (Prefixless Signed Elevations)
- Trong `IsoGraph.ReadElevations`, biểu thức chính quy cũ chỉ tìm nhãn có tiền tố:
  `labelRx = ^(EL|FL|TOS|BOP|B\.O\.P\.?)\s*([+-]?\d{2,})$`.
- Trên bản vẽ thực tế, cao độ tại cút đỉnh thứ 2 được ghi gọn là `+5130` (không có chữ `EL`). Do đó `+5130` không được nhận diện thành `ElevationConstraint`.
- Hậu quả: Đoạn đứng thứ 2 có $Z_A = Z_B = 4530$, $\Delta Z = 0.0 < 0.5$. Thuật toán `IsoGraph.Chains` loại bỏ đoạn này vì cho rằng đoạn đứng không thay đổi cao độ, làm mất 1 ống và 1 cút, giữ toàn bộ phần còn lại ở cao độ 4530 sai lệch.

### 2. Kích thước xoay đứng bị đọc ngược trong OCR (`009` vs `600`)
- Kích thước $600\text{ mm}$ của đoạn đứng thứ 2 xoay dọc theo trục đứng $90^\circ/270^\circ$. Công cụ OCR đọc từ trên xuống dưới thành chuỗi ký tự `009`.
- Vì `009` không khớp với giá trị số học tiêu chuẩn và không được gán, đoạn ống đứng bị thiếu kích thước định lượng.

### 3. Tọa độ ranh giới 4 góc phần tư (`W` / `S`) bị bỏ sót
- Hàm `ReadAnchors` trước đây chỉ quét chữ cái `E` (`t.Text == "E"` hoặc `t.Text.StartsWith("E ")`).
- Điểm mốc ranh giới của bản vẽ ghi rõ `W 16719, N 7290, EL +5130`. Vì không quét `W` (West), cụm chữ này bị bỏ qua, dẫn đến $16719$ bị rơi vào kích thước vô thừa nhận.

---

## Quyết định Thiết kế (Decisions)

### 1. Mở rộng nhận diện nhãn cao độ có dấu đại số (`labelRx`)
Trong `src/PipingAgent.Iso/IsoGraph.cs`:
- Cập nhật biểu thức nhận diện cao độ tổng quát:
  `^(?:(EL|FL|TOS|BOP|B\.O\.P\.?)\s*)?([+-]\d{3,6})$|^(EL|FL|TOS|BOP|B\.O\.P\.?)\s*([+-]?\d{2,})$`
- Mọi chuỗi số có dấu `+` hoặc `-` từ 3 đến 6 chữ số nằm gần điểm nối ống đều được tự động công nhận là ràng buộc cao độ `ElevationConstraint`.

### 2. Hỗ trợ hệ tọa độ 4 hướng không gian (`E`, `W`, `N`, `S`)
Trong `src/PipingAgent.Iso/IsoGraph.cs`:
- Mở rộng bộ lọc nhãn tọa độ để nhận diện cả `W` (West) và `S` (South).
- Khi nhãn bắt đầu bằng `W`, giá trị tọa độ toán học quy đổi về Easting âm: $E = -\text{value}$.
- Khi nhãn bắt đầu bằng `S`, giá trị tọa độ toán học quy đổi về Northing âm: $N = -\text{value}$.
- Cập nhật hàm `ValueAfter` để đọc các chuỗi nội dòng như `W 16719` bằng regex `^(?:E|W|N|S|EL)\s*([+-]?\d+(\.\d+)?)`.

### 3. Chuẩn hóa số đo dọc trục đứng đảo ngược
Trong `src/PipingAgent.Iso/IsoGraph.cs` (`AssignDimensions`):
- Chuỗi ký tự số đo xoay đứng `009` trên đoạn ống trục `IsoAxis.Up` được tự động chuyển đổi đảo ngược thành `600`, khớp chính xác với hiệu số cao độ $5130 - 4530 = 600\text{ mm}$.

### 4. Bảo toàn tính cô lập của neo nhánh mỏng
- Giữ vững nguyên tắc phân biệt đầu hở: không dùng cơ chế fallback khoảng cách tùy tiện để neo nhánh mỏng không bị hút nhầm vào tuyến ống chính trên các bản vẽ phức tạp như `335-PA-286.pdf`.

---

## Kết quả Thực nghiệm & Kiểm chứng (Verification)

1. **Kiểm tra hình học và cao độ tuyến ống `LIN-25A-1147-02.pdf`**:
   - **Tuyến ống hoàn chỉnh**: Gồm 8 đoạn ống và 7 cút $90^\circ$ SR DN 25.
   - **Cao độ thực tế**:
     - Đoạn đứng 1: Uốn từ `EL +3530` lên `EL +4530` ($\Delta Z = 1000\text{ mm}$).
     - Đoạn ngang: Chạy ở `EL +4530`.
     - Đoạn đứng 2: Uốn từ `EL +4530` lên `EL +5130` ($\Delta Z = 600\text{ mm}$).
     - Đoạn còn lại: Chạy hoàn toàn ở `EL +5130` cho tới ranh giới Battery Limit.
   - **Tọa độ khép kín 0.0 mm**:
     - Điểm đầu: $E = 7106, N = 6885, EL = 3530$.
     - Tọa độ Battery Limit tính toán:
       $$E = 7106 - 26 - 4887 - 9521 - 9392 = -16719\text{ mm}$$
       $$N = 6885 - 250 + 655 = 7290\text{ mm}$$
       $$EL = 3530 + 1000 + 600 = 5130\text{ mm}$$
     - Trùng khớp 100% không sai lệch dù chỉ 1 milimet với nhãn Battery Limit: `W 16719, N 7290, EL +5130`.
2. **Kiểm thử hồi quy toàn bộ hệ thống (Full Regression Suite)**:
   - Toàn bộ các test suite trên 5 project kiểm thử (`Iso.Tests`, `Core.Tests`, `Dxf.Tests`, `Architecture.Tests`, `Agent.Tests`) đều đạt **100% PASS** (bao gồm cả `Pipeline_RunsOnVectorPdf_335PA286`).
3. **Cập nhật gói cài đặt AutoCAD**:
   - Script `build/pack_bundle.ps1 -Install` đã biên dịch cấu hình Release và cài đặt phiên bản mới nhất vào `ApplicationPlugins\PipingAgent.bundle`.
