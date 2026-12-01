# ADR 0038: Tubing Offset Jog Preservation and Terminal Fitting Disambiguation

## Status
Accepted

## Context
Trên các bản vẽ Isometric đường ống Instrument Tubing (ví dụ tuyến `0.5_T-AIR-001-S3H3-N_SH1-Model.pdf`), các đoạn giật cấp (offset jog) thường được tạo bởi cặp co uốn $45^\circ$ liên tiếp (`2 BEND RADIUS 45`). 
Hai vấn đề kỹ thuật phát sinh trong quá trình số hóa và dựng hình 3D:
1. **Biến dạng góc uốn co thứ hai (135° Hairpin)**: Trên bình diện bản vẽ 2D isometric, đoạn ống sau co thứ hai có thể được họa viên vẽ chiếu theo góc $210^\circ$ do hạn chế khung vẽ. Nếu thuật toán quét đọc trực tiếp vector 2D này mà không duy trì vector quán tính của đoạn nghiêng (Skew segment), góc lệch hướng tại co thứ hai bị tính thành $135^\circ$ (tạo thành góc nhọn chữ V gập ngược vào thân ống), vi phạm trực tiếp góc uốn danh định $45^\circ$ của bản vẽ.
2. **Nhầm lẫn phụ kiện bít cuối tuyến với van bi**: Tại điểm cuối tuyến (`CLOSED`), phụ kiện gồm có đầu nối xuyên vách (Bulkhead Union) và nút bít ren (Tube Plug / CPA) có chứa các trường kích thước hình học `NUT_OD` và `BODY_OD`. Bộ dựng hình 3D `AcadBuilder` kiểm tra điều kiện lỏng lẻo dẫn đến việc áp dụng mô hình van bi tay gạt (`TubeBallValve`) cho cả phụ kiện bít cuối tuyến, tạo ra khối van giả không có trong thiết kế.

## Decision
1. **Duy trì góc uốn 45° cho cặp uốn giật cấp (Offset Jog)**:
   - Trong `IsoGraph.Step`, khi đoạn hiện tại nằm sau một đoạn nghiêng (`prevSeg.Axis == IsoAxis.Skew`) và bản vẽ định nghĩa co $45^\circ$, vector phương ngang tiếp theo phải cùng hướng với thành phần trục tương ứng của vector đoạn nghiêng (`comp = skewDir.X/Y/Z > 0`).
   - Đảm bảo cả hai vị trí uốn đều đạt góc uốn chuẩn $\theta = 45.0^\circ$ với bán kính uốn $R = 45.0\text{ mm}$, khôi phục đúng hình học của cặp co uốn giật cấp.
2. **Tách biệt hoàn toàn mô hình hóa phụ kiện bít và van bi**:
   - Trong `AcadBuilder.Component`, thu hẹp điều kiện `isTubeValve` chỉ áp dụng cho cấu kiện van thực sự (`c.Type == "tube_ball_valve"` hoặc `c.Type.StartsWith("valve")`).
   - Phụ kiện bít `bulkhead_union` được dựng đúng khối hình học thân trụ kết hợp đai ốc lục giác (Nut solid).
   - Phụ kiện bít `tube_plug` / `plug` / `cap` được dựng đúng khối nút bít ren lục giác tiêu chuẩn theo mã sản phẩm Hy-Lok `CPA`.

## Consequences
- **Ưu điểm**:
  - Loại bỏ hoàn toàn van bi vẽ nhầm tại điểm bít nhánh trên.
  - Co thứ hai uốn chuẩn $45^\circ$, loại bỏ biến dạng góc nhọn $135^\circ$ hình chữ V.
  - Mô hình 3D khớp chính xác 100% với ghi chú `2 BEND RADIUS 45` và BOM của bản vẽ ISO.
- **Rủi ro & Giảm thiểu**:
  - Kiểm thử hồi quy tự động trong `BuildPlanAir001Tests` xác nhận các góc uốn $45^\circ$ và kiểm tra duy nhất một van `MV-4102` trong toàn bộ mô hình.
