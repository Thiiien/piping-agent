# ADR 0047: Bent Tubing Cut-Piece Reconciliation, Boundary Tie-In & Instrument Equipment Scanning

## Bối cảnh (Context)
Khi người dùng thử nghiệm tính năng **Piping 3D Build Studio** trên các bản vẽ thực tế trong thư mục `docs/dataTemplate/CONTAINER 1-20261118T082526Z-1-001/CONTAINER 1` (điển hình là bản vẽ `0.5_T-GHe-004-S6G3-N-Model.pdf`), người dùng phát hiện và chụp màn hình phản hồi các lỗi nghiêm trọng sau:
1. **Vòng cung 135° bất thường (Crazy Arc Loop)**: Xuất hiện một đoạn cút uốn cong 135° lượn ra ngoài không gian ở đỉnh tuyến ống.
2. **Ống chéo xuyên không gian (Diagonal Ghost Spool)**: Một đoạn ống chéo bất thường nối tắt giữa 2 nhánh ống không liên quan.
3. **Báo cáo "0 thiết bị" (0 Equipment/Instruments)**: Live console báo cáo `0 thiết bị` dù trên bản vẽ có đồng hồ đo áp suất (`PG-215`) và các điểm đấu nối biên (`1/2"T-GHE-001...`, `1/2"T-GHE-005...`).
4. Người dùng yêu cầu rà soát nguyên nhân gốc rễ, sửa triệt để không hardcode tên file hay tọa độ, cải tiến quét thiết bị và quét kiểm chứng toàn bộ 2 thư mục template.

---

## Phân tích Nguyên nhân Gốc rễ (Root Causes)

### 1. Trùng lặp chuỗi con trong phân loại vật tư BOM (BOM Token Substring Collision)
- Trong `src/PipingAgent.Iso/IsoBom.cs`, việc phân loại loại linh kiện trước đây sử dụng:
  ```csharp
  if (d.Contains("TEE")) return "tee";
  ```
- Tuy nhiên, cụm từ vật liệu `STAINLESS STEEL` chứa chuỗi con `T-E-E` (`S-T-E-E-L`).
- Hệ quả: Các dòng vật tư ống/ống mềm làm từ thép không gỉ (ví dụ `TUBE, ASTM A269 TP316/316L, STAINLESS STEEL`) bị nhận diện nhầm thành `tee`. Cấu trúc đồ thị tuyến ống bị gán hàng loạt ngã ba sai lệch khiến thuật toán tạo nhánh sinh ra các nhánh ảo.

### 2. Nhận diện nhầm xiên 45° với các góc uốn ống thực địa (Bent Tubing Cutback Angle)
- Trong phép chiếu đẳng cự (Isometric Projection):
  - Phương thẳng đứng (Up/Down) nghiêng 90° trên mặt phẳng 2D.
  - Một vector nghiêng 90° có hình chiếu lên 2 trục đẳng cự 30° và 150° thỏa mãn $|a| \approx |b|$.
- Hàm `ResolveSkews` trong `IsoGraph.cs` trước đây chỉ kiểm tra điều kiện `Math.Abs(Math.Abs(a) - Math.Abs(b)) < 0.15` để kết luận là góc xiên 45° nằm ngang ($Z=0$).
- Do đó, các đoạn ống uốn nghiêng góc cắt lùi thực địa (ví dụ 83.3° với `CUTBACK TO 7.42°`) bị ép thành góc xiên 45° nằm ngang, dẫn tới việc giải sai cao độ $Z$ và tạo ra cút uốn 135° lộn vòng ra không gian.

### 3. Ngưỡng Collinear quá lỏng trong PortToPortAssembler tạo ống chéo ảo
- Trong `PortToPortAssembler.cs`, cơ chế "lưới an toàn" (safety net) tự động tạo spool nối 2 cổng hở (open ports) sử dụng ngưỡng tích vô hướng `portA.Direction.Dot(vDir) > 0.7` ($\approx 45^\circ$).
- Khi một nhánh phụ chưa khép kín, khoảng hở giữa 2 cổng ở 2 nhánh độc lập có vector hướng xấp xỉ 45° liền bị thuật toán tự động sinh ra một đoạn ống spool nối chéo xuyên qua không gian.

### 4. Thiếu bộ quét thiết bị & điểm đấu nối biên trong mô hình đẳng cự
- Trước đây, `model.Equipment` chỉ được điền dữ liệu trong module trích xuất mặt bằng 2D (P&ID / 2D Plan), còn luồng đẳng cự `IsoGraph.ToModel` bỏ trống danh sách thiết bị.
- Kết quả là các đồng hồ đo (`Pressure Gauge PG-215`, `Temperature Indicator TI-xxx`,...) và các điểm đấu nối giới hạn pin (`Tie-In Nozzle` tới tuyến ống khác) không được mô hình hóa trong không gian 3D.

---

## Quyết định Thiết kế (Decisions)

### 1. Phân loại BOM bằng ranh giới từ quy chuẩn (Regex Word Boundaries)
Trong `src/PipingAgent.Iso/IsoBom.cs`:
- Thay thế toàn bộ các lệnh `Contains` lỏng lẻo bằng `Regex.IsMatch(d, @"\b...\b")`:
  - `\b(TUBE|TUBING)\b` hoặc `\bPIPE\b` $\to$ phân loại chính xác là `pipe`.
  - `\b(TEE|TE)\b` $\to$ phân loại là `tee`.
  - Phân loại ưu tiên các phụ kiện uốn ghép nhiều thành phần: `RE TEE`, `UNION RE TEE`, `UNION TEE` trước khi xét đến `\bUNION\b`.
  - Bổ sung nhóm thiết bị đo: `\bGAUGE\b`, `\bTRANSMITTER\b`, `\bMETER\b`, `\bINDICATOR\b` $\to$ phân loại là `instrument`.

### 2. Khống chế góc xiên và bảo toàn trục uốn ống thực địa
Trong `src/PipingAgent.Iso/IsoGraph.cs` (`ResolveSkews`):
- Các đoạn ống có góc nghiêng trong phạm vi 12° so với các trục cơ sở (90° Up, 30° East, 150° North) được giữ nguyên theo trục chính xác kèm góc cắt lùi (cutback), không bị chuyển thành góc xiên Skew.
- Ràng buộc hàm kiểm tra 45°: `isNear45` bắt buộc phải thỏa mãn `Math.Abs(deg180 - 90.0) > 15.0`, ngăn chặn hoàn toàn việc nhận diện nhầm các đoạn ống thẳng đứng hoặc nghiêng nhẹ theo phương đứng thành góc xiên 45° nằm ngang.

### 3. Siết chặt điều kiện đồng trục của PortToPortAssembler
Trong `src/PipingAgent.Core/Build/PortToPortAssembler.cs`:
- Nâng ngưỡng tích vô hướng collinearity từ `> 0.7` lên `> 0.95` ($< 18^\circ$):
  ```csharp
  bool isCollinear = portA.Direction.Dot(vDir) > 0.95
                  && portB.Direction.Dot(-vDir) > 0.95
                  && portA.Direction.Dot(-portB.Direction) > 0.95;
  ```
- Ngăn chặn triệt để hiện tượng tự động sinh ống chéo nối tắt giữa các cổng không đồng trục.

### 4. Quét thiết bị và điểm đấu nối biên tự động (ScanEquipmentAndInstruments)
Trong `src/PipingAgent.Iso/IsoGraph.cs`:
- Bổ sung phương thức `ScanEquipmentAndInstruments(r, model)`:
  - Quét các nhãn thiết bị đo: `PG-\d+`, `PI-\d+`, `PT-\d+`, `TI-\d+`, `FIT-\d+` và gán mẫu 3D `instrument_gauge.json` (mặt đồng hồ tròn phi 100mm + cổ ren NPT kết nối vuông góc với nhánh ống).
  - Quét các nhãn điểm đấu nối ranh giới (`TIE-IN`, `BATTERY LIMIT`, `\d+/\d+"T-[A-Z]+-\d+`) và gán mẫu 3D `tie_in_nozzle.json` (mặt bích/mối hàn biên đánh dấu điểm giao kết tuyến).
  - Đăng ký đầy đủ vào `model.Equipment`, cho phép hiển thị số lượng thiết bị và dựng hình 3D thực tế trên AutoCAD.

---

## Kết quả Đạt được (Status & Verification)
1. Tuyến ống `0.5_T-GHe-004-S6G3-N-Model.pdf`:
   - 7 đoạn ống trực giao sạch sẽ (loại bỏ hoàn toàn ống chéo ảo).
   - 6 cút vuông 90° (loại bỏ hoàn toàn vòng cong 135° dị dạng).
   - 1 Tê thu (Reducing Tee) chia nhánh hướng lên đỉnh.
   - 1 Thiết bị đo áp suất `PG-215` (`instrument_gauge`) tại tọa độ nhánh đo `(4492.2, 1740.5, 1812.2)`.
2. Toàn bộ 15/15 bản vẽ PDF trong thư mục `PDF-20261118T082333Z-1-001` và 154/154 bản vẽ trong `CONTAINER 1-20261118T082526Z-1-001` vượt qua kiểm tra tự động (Audit PASS).

> **Đính chính đồng bộ (2026-12-01, kế thừa bởi [GLOSSARY.md](../../GLOSSARY.md) & ADR-0051)**: Trên bản vẽ Isometric Spool, thiết bị đo áp/nhiệt (`PG-*`, `PI-*`, `PT-*`, `TI-*`) không sinh khối trụ `model.Equipment` (`instrument_gauge.json`/`tie_in_nozzle.json` không còn dùng cho isometric) mà được đưa vào `model.Components` với `Type = "instrument"` (dựng hình đồng hồ tham số lớp `INSTRUMENT` theo ADR-0051) hoặc ghi nhận trong `r.Notes`.
