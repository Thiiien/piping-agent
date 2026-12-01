# ADR-0031: Data-Driven Reducer Modeling and ACIS Frustum Robustness (Mô hình hóa Côn thu Hướng Dữ liệu và Bền vững Hóa Hình học Nón cụt ACIS)

## Bối cảnh và Quyết định

Trong quá trình xây dựng mô hình đường ống 3D từ bản vẽ thiết kế 2D và Isometric, hệ thống phát sinh các lỗi nghiêm trọng liên quan đến Côn thu (Reducer):
1. **Lỗi ACIS Modeling Exception (`eInvalidInput`)**: Trong bộ nhân mô hình hóa AutoCAD Brep/ACIS, phương thức `Solid3d.CreateFrustum(length, rBase, rBase, rTop)` quy định nghiêm ngặt bán kính đáy $rBase \ge rTop$. Khi côn thu hướng đầu nhỏ về phía gốc ống ($rNear < rFar$), AutoCAD ném ngoại lệ `eInvalidInput`, khiến khối nón cụt bị bỏ qua âm thầm trong khối `try/catch` ở `AcadBuilder.cs`.
2. **Lệch chuẩn tra cứu Spec Catalog (`"RED"` vs `"REDUCER_CONCENTRIC"`)**: Trong tệp tiêu chuẩn ASME B16.9 (`data/catalog/asme-b16.9.json`), mã phụ kiện côn thu được quy ước là `"RED"`, nhưng các mô-đun bóc tách lại gọi `"REDUCER_CONCENTRIC"`, khiến tra cứu catalog luôn thất bại và trả về null.
3. **Mất chuyển tiếp đường kính ống sau khi cắt (`SplitPipe Diameter Disconnect`)**: Hàm `SplitPipe` trong `BuildPlanExtras.cs` trước đây sao chép nguyên trạng $DN$ và $OD$ của đoạn ống ban đầu cho cả 2 đoạn ống con trước và sau côn thu, khiến đoạn ống phía đầu thu nhỏ vẫn bị ép mang đường kính lớn.
4. **Thiếu hỗ trợ Côn thu trong tương tác Agent và nâng cấp 3D**: `DocumentSession.cs` chỉ mới hỗ trợ co, tê, bích, van; khi người dùng yêu cầu vẽ hoặc nâng cấp côn thu (`reducer`), hệ thống vẽ ra khối hộp generic hoặc nhận nhầm thành van.

Để giải quyết triệt để các vấn đề trên và bảo đảm côn thu được dựng chính xác 100% trong mọi tình huống, chúng tôi quyết định chuẩn hóa:

### 1. Bền vững hóa hình học nón cụt ACIS (ACIS Frustum Robustness)
- Trong `AcadBuilder.cs` và `DocumentSession.cs`:
  - Luôn khởi tạo `CreateFrustum` với $rBase = \max(rNear, rFar)$ và $rTop = \min(rNear, rFar)$, bảo đảm điều kiện $rBase \ge rTop$ luôn được thỏa mãn tuyệt đối.
  - Khi $rNear < rFar$ (côn thu mở rộng dọc theo trục vector hướng), áp dụng phép biến đổi xoay $180^\circ$ (`Matrix3d.Rotation(Math.PI, AcVector3d.XAxis, AcPoint3d.Origin)`) trước khi căn chỉnh theo hệ trục trực chuẩn (`AlignVector`/`Align`), bảo toàn hoàn hảo hướng đặt hình học mà triệt tiêu hoàn toàn ngoại lệ `eInvalidInput`.

### 2. Chuẩn hóa phân giải Catalog 3 tầng và chuẩn hóa bí danh (Fitting Alias Normalization)
- Bổ sung hàm `PipeCatalog.NormalizeFittingType`: Tự động ánh xạ mọi định dạng tên gọi (`REDUCER`, `REDUCER_CONCENTRIC`, `CON_RED`, `REDUCER-CON`) về mã tiêu chuẩn `"RED"` (và `"RED_ECC"` cho côn thu lệch tâm).
- Bổ sung quy cách phụ kiện `RED` cho cỡ nhỏ $DN15$ ($H = 38\text{ mm}$) trong `asme-b16.9.json`.
- Áp dụng phân cấp 3 tầng nghiêm ngặt:
  - Tầng 1: Kích thước $H$ và cặp cỡ $DN_1 \times DN_2$ từ bản vẽ / BOM.
  - Tầng 2: Tra cứu Spec Catalog JSON (`asme-b16.9.json` và `asme-b36.10.json`).
  - Tầng 3: Dự phòng tỷ lệ hình học Phương án B ($H = \text{round}(\max(DN_1, DN_2) \times 0.75 + 50)$) kèm phát sinh cảnh báo `R-CAT-01`.

### 3. Bảo toàn đường kính hai phía khi cắt ống (Diameter Transition Preservation)
- Trong `BuildPlanExtras.SplitPipe`: Cập nhật logic phân rã để đoạn ống phía đầu gần mang đúng $DN_{near} / OD_{near}$, và đoạn ống phía đầu xa mang đúng $DN_{far} / OD_{far}$.
- Trong `GraphBuilder.cs`: Tự động nhận diện điểm nối giữa hai đoạn ống thẳng hàng khác cỡ ($DN_1 \ne DN_2$) thành nút `NodeKind.Reducer`, tự động tính toán khoảng cắt lùi ($H/2$) cho từng đoạn ống và đưa vào kế hoạch dựng hình `BuildPlan`.

### 4. Tích hợp toàn diện Côn thu trong Agent Live CAD Session
- Bổ sung `Build3dReducer` (tạo khối 3D nón cụt Solid3d với siêu dữ liệu kỹ thuật XData) và `Build2dReducerBlock` (tạo block 2D hình thang chuẩn) vào `DocumentSession.cs`.
- Hỗ trợ đầy đủ các lệnh can thiệp `add_component` với `component_type = "reducer"` và `upgrade_to_3d` cho các block côn thu 2D.

## Các lựa chọn đã bị bác bỏ

- **Bác bỏ việc bắt lỗi `try/catch` rồi bỏ qua côn thu**: Che giấu lỗi kỹ thuật, dẫn đến mô hình thiếu linh kiện quan trọng trên tuyến.
- **Bác bỏ việc giữ nguyên một kích thước ống cho cả hai đầu côn thu**: Vi phạm nguyên tắc bảo toàn hình học cơ khí và sai lệch hoàn toàn khi tính khối lượng vật tư (MTO).
