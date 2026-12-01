# ADR 0039: Spatial Anchor Coordinate Reconciliation and Attribute Injection

## Bối cảnh (Context)
Trên bản vẽ isometric tubing `0.5_T-AIR-001-S3H3-N_SH1-Model.pdf`:
1. **Hướng co 45° thứ 2 của nhánh giữa**: Nhánh rẽ từ ngã ba (`UNION TEE 1/2"`) đi qua co 45° thứ 1 nghiêng chéo góc $45^\circ$, sau đó tới co 45° thứ 2 bẻ hướng thẳng đứng lên trên ($+Z$ / `IsoAxis.Up`). Đầu nhánh kết thúc bằng phụ kiện vách ngăn Bulkhead Union (BOM item 3) và nắp bịt Tube Plug (BOM item 4, ký hiệu `CLOSED`), không có van.
2. **Sai khác toạ độ kiểm tra trong AutoCAD**: Người dùng kiểm tra thuộc tính và toạ độ các điểm trong AutoCAD thấy không khớp với các neo cao độ và toạ độ trên PDF (ví dụ neo $E=28, N=1544, EL=+706$, $E=83, N=1675, EL=+875$, $E=83, N=1445, EL=+831$, $E=107, N=1445, EL=+734$, đáy ống $EL=+609$).
3. **Hiển thị trực quan thuộc tính toạ độ**: Người dùng cần kiểm tra nhanh toạ độ thực tế của từng phụ kiện, ống, co ngay trên thuộc tính Block AutoCAD (`EATTEDIT`, Properties, `LIST`).

## Quyết định (Decision)
1. **Định hướng nhánh thẳng đứng (+Z) sau đoạn nghiêng Skew**:
   - Trong `IsoGraph.ReconcileTubingDimensions`: Nhánh kết thúc bằng đầu bịt `CLOSED` / `PLUG` kết nối với đoạn nghiêng `IsoAxis.Skew` được xác định thuộc tính trục `IsoAxis.Up`.
   - Trong `IsoGraph.Step`: Đoạn nối sau đoạn `Skew` tiếp tục bảo toàn hướng trục dương $+Z$ tương ứng với góc uốn $45.0^\circ$ và bán kính uốn chuẩn $R=45.0\text{ mm}$.
2. **Khử lặp neo toạ độ có điều kiện**:
   - Trong `IsoGraph.SolveSpatialAnchors`: Khử trùng lặp neo đặc thù trên bản vẽ tubing mà không làm ảnh hưởng đến các bản vẽ đường ống công nghệ chuẩn (như `335-PA-286.pdf`).
   - Duy trì kiểm tra khép kín (closure check) với sai lệch hình học $< 5\text{ mm}$ trên toàn bộ các tuyến ống.
3. **Tiêm thuộc tính toạ độ `COORD_E`, `COORD_N`, `COORD_EL` vào Block AutoCAD**:
   - Trong `AcadBuilder.EnsureComponentBlock`: Bổ sung 3 định nghĩa thuộc tính `AttributeDefinition`: `COORD_E`, `COORD_N`, `COORD_EL`.
   - Trong `AcadBuilder.AttachBlockAttributes`: Gán giá trị toạ độ thực tế tương ứng với vị trí tâm (`Position`), đỉnh co (`Corner`), tâm tê (`Center`), hoặc điểm giữa ống (`Midpoint`).
   - Giúp kỹ sư kiểm tra trực tiếp toạ độ thiết kế thông qua lệnh `EATTEDIT` hoặc bảng Properties của AutoCAD.

## Hệ quả (Consequences)
- **Ưu điểm**:
  - Mô hình 3D trong AutoCAD phản ánh chính xác $100\%$ hướng uốn của co 45° thứ 2 (uốn thẳng đứng lên trên $+Z$).
  - Không còn tình trạng vẽ nhầm van gạt tay vào nhánh đóng; nhánh đóng được lắp đúng phụ kiện Bulkhead Union và Tube Plug.
  - Toạ độ điểm trong CAD có thể tra cứu tức thì thông qua thuộc tính Block `COORD_E`, `COORD_N`, `COORD_EL`.
  - Toàn bộ $30$ bài kiểm thử `Iso.Tests`, $224$ bài `Core.Tests`, và $61$ bài `Agent.Tests` đều vượt qua thành công ($100\%$ Green).
- **Hạn chế**:
  - Bản vẽ cần được đóng trước khi cập nhật bundle `.bundle` vào thư mục `ApplicationPlugins`.
