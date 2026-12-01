# Data-Driven Parametric Component Modeling and Catalog Resolution (Mô hình hóa Cấu kiện Tham số theo Dữ liệu và Phân giải Danh mục)

## Bối cảnh và Vấn đề

Trước đây, hệ thống can thiệp bản vẽ (`cad_propose_mutation`) chỉ hỗ trợ một loại hình học duy nhất là `add_pipe` (vẽ đoạn ống thẳng). Khi người dùng yêu cầu vẽ các cấu kiện khác như Mặt bích (Flange), Co uốn (Elbow), Tê (Tee), hay Van (Valve), hệ thống buộc phải "ép kiểu" tất cả thành một đoạn ống thẳng.

Nếu giải quyết bằng cách viết cứng các hàm vẽ riêng lẻ với kích thước cố định trong code C#, hệ thống sẽ mất đi tính linh động: mỗi khi dự án thay đổi Piping Spec, đổi cấp áp lực (Class 150, 300, 600) hoặc dùng tiêu chuẩn khác (JIS, DIN/EN, hay In-house Spec của nhà máy), lập trình viên sẽ phải mở code để lập trình và biên dịch lại.

## Quyết định Thiết kế (Decisions)

1. **Kiến trúc Data-Driven 100% (Không đóng cứng kích thước trong code)**:
   - Toàn bộ kích thước cấu kiện được truy vấn động từ hệ thống Danh mục 3 tầng (ADR-16):
     - Flange: Đường kính ngoài $OD$, chiều dày bích $t_f$, chiều dài cổ $L$, đường kính vòng bu lông $BC$ (ASME B16.5, JIS B2220, DIN EN 1092-1).
     - Elbow: Bán kính tâm-mặt $A$ (90° Long Radius), $B$ (45°), và đường kính ngoài $OD$ (ASME B16.9, EN 10253).
     - Tee: Tâm-mặt chạy $C$, tâm-mặt nhánh $M$, và $OD$ (ASME B16.9).
     - Valve: Khoảng cách mặt-mặt $L$ (Face-to-Face theo ASME B16.10).
   - Mã nguồn C# chỉ giữ các thuật toán tạo hình tham số (Parametric Rendering Formulas) dựa trên các biến này. Khi có Spec mới, người dùng chỉ cần thêm tệp Spec JSON vào thư mục `catalogs/` mà không cần sửa 1 dòng code C#.

2. **Mở rộng các thao tác chuyên biệt trong `cad_propose_mutation`**:
   - `add_flange`: Vẽ mặt bích (Weld Neck, Slip-On, Blind).
   - `add_elbow`: Vẽ co uốn (90° Long Radius, Short Radius, 45°).
   - `add_tee`: Vẽ tê đều hoặc tê thu.
   - `add_valve`: Vẽ van (Gate, Globe, Ball, Check).
   - `add_component`: Thao tác tổng quát nhận `component_type`.

3. **Cơ chế Ưu tiên Block mẫu của Dự án (Project Block Priority)**:
   - Nếu bản vẽ hiện hành hoặc `ConventionProfile` đã có sẵn định nghĩa Block DWG cho cấu kiện đó: Hệ thống ưu tiên chèn chính Block mẫu của dự án (scale theo kích thước thực).
   - Nếu bản vẽ chưa có Block: Hệ thống tự động vẽ theo Hình học tham số chuẩn kỹ thuật (đường tâm, bản bích, cung uốn, ký hiệu van bow-tie, nhãn kích thước chuẩn).

4. **Phân giải Tiêu chuẩn/Spec theo ngữ cảnh (Context-Aware Spec Binding)**:
   - Ưu tiên 1: Spec được nêu rõ trong câu lệnh người dùng (ví dụ: *"theo spec JIS"*, *"class 300"*).
   - Ưu tiên 2: Spec cấu hình trong `ConventionProfile.FittingStandard` / `PipeStandard` của bản vẽ đang mở.
   - Ưu tiên 3: Tiêu chuẩn mặc định của hệ thống (`ASME-B16.5` cho bích, `ASME-B16.9` cho co/tê, `ASME-B16.10` cho van).

## Hệ quả & Lợi ích

- **Mở rộng vô hạn**: Hỗ trợ mọi tiêu chuẩn đường ống quốc tế và spec riêng của nhà máy chỉ bằng tệp JSON.
- **Thẩm mỹ & Chuẩn kỹ thuật**: Bản vẽ thể hiện đúng quy cách hình học và kích thước thật thay vì chỉ vẽ ống thẳng.
- **Tương thích hoàn toàn với Undo & Select**: Tất cả cấu kiện mới đều được thực thi trực tiếp, tự động zoom và select (ESC để bỏ chọn, Ctrl+Z để hoàn tác).
