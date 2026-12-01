# ADR-25: Degenerate Vector Guard and PDF Isometric Geometry Cleansing (Phòng Vệ Véc-tơ Suy Biến và Làm Sạch Hình Học Bản Vẽ Isometric PDF)

## Bối cảnh và Thách thức

Khi kỹ sư sử dụng lệnh `PA_ISO` để tái tạo không gian đường ống 3D từ các bản vẽ Isometric định dạng PDF (được import vào AutoCAD qua lệnh `PDFIMPORT` hoặc mở trực tiếp tệp PDF):
1. **Lỗi dừng đột ngột (Unhandled Pipeline Crash)**: Quá trình phân tích đồ thị `IsoGraph.Analyze` bị crash đột ngột với thông báo ngoại lệ:
   ```
   System.InvalidOperationException: Không chuẩn hoá được véc-tơ không.
      at PipingAgent.Core.Geometry.Vector2.Normalized()
      at PipingAgent.Iso.IsoGraph.Chains(IsoResult r)
      at PipingAgent.Iso.IsoGraph.AssignSegmentSizes(IsoResult r)
   ```
2. **Hệ quả dây chuyền khi dựng 3D (`PA_BUILD`)**: Do lệnh `PA_ISO` bị crash giữa chừng, mô hình không gian trung gian (IR) không thể khởi tạo và lưu vào phiên làm việc. Khi người dùng tiếp tục gõ `PA_BUILD`, lệnh kết thúc nhanh chóng trong vài chục mili-giây với kết quả `0 pipes built`, không hề xuất hiện mô hình ống nào trên không gian 3D.
3. **Nguyên nhân kỹ thuật**:
   - Tệp PDF vector khi trích xuất hoặc import vào AutoCAD chứa rất nhiều đối tượng hình học phụ: mũi tên chỉ hướng, nét chấm trang trí, viền mũi tên, hoặc các đoạn nét bị cắt rời siêu ngắn có chiều dài thực trên giấy $L \approx 0$.
   - Trong quá trình bắt điểm mút (`Snap`), nếu khoảng cách giữa điểm đầu $A$ và điểm cuối $B$ nhỏ hơn bán kính dung sai (`_o.Snap`), hai đầu mút bị kéo về cùng một tọa độ điểm (`Snap(a) == Snap(b)`), khiến $s.A == s.B$.
   - Tương tự, sau các bước kéo giao điểm góc co (`JoinCorners`), các đoạn ống ngắn có thể bị co hoàn toàn về 1 đỉnh.
   - Khi `Chains` hoặc `ResolveSpans` tính toán véc-tơ chỉ phương chuỗi ống bằng biểu thức `(s.B - s.A).Normalized()`, phương thức `Normalized()` của `Vector2` ném ra ngoại lệ `InvalidOperationException` nếu chiều dài véc-tơ bằng 0.

## Quyết định Thiết kế (Decisions)

Áp dụng chiến lược **Phòng vệ 2 lớp (Defense-in-Depth)** kết hợp làm sạch hình học triệt để:

### 1. Làm sạch đối tượng suy biến tại cửa ngõ và các bước biến đổi (`Cleansing Pass`)
- Trong `IsoGraph.cs`:
  - **Cửa ngõ ban đầu**: Khi duyệt các nét ống chính `lines.Where(IsPipeLine)`, tính toán điểm sau khi snap: `sa = Snap(a)`, `sb = Snap(b)`. Nếu khoảng cách giữa chúng `sa.DistanceTo(sb) < 1e-3` mm thì bỏ qua ngay lập tức, không đưa đoạn suy biến vào `r.Segments`.
  - **Sau khi nối góc co (`JoinCorners`)**: Thực hiện thanh lọc toàn diện `r.Segments.RemoveAll(s => s.A.DistanceTo(s.B) < 1e-3)` để loại bỏ mọi đoạn thẳng bị co về 0 sau khi dịch chuyển đầu mút tới giao điểm mới.
  - **Trong quá trình bắc cầu (`Bridging`)**: Chỉ tạo cầu nối nếu khoảng cách `p.DistanceTo(best.Value) >= 1e-3`.
  - **Trong quá trình tách đoạn (`SplitAt / NodeAt`)**: Nếu điểm chân đường gióng `foot` trùng với đầu mút `seg.A` hoặc `seg.B` (khoảng cách `< 1e-3`), không tạo đoạn `tail` rỗng.

### 2. Phòng vệ toán học ở cấp độ cơ sở (`Safe Normalization Guard`)
- Trong `PipingAgent.Core.Geometry` (`Point2.cs` và `Point3.cs`):
  - Bổ sung phương thức `SafeNormalized(Vector2/Vector3 fallback = default)`. Khi độ dài véc-tơ nhỏ hơn $10^{-12}$, phương thức trả về `fallback` (hoặc `Vector.Zero`) thay vì ném ngoại lệ dừng luồng.
  - Giữ nguyên phương thức `Normalized()` để không phá vỡ tính tương thích ngược với các kiểm thử đơn vị toán học nghiêm ngặt.
- Trong `IsoGraph.cs`:
  - Thay thế toàn bộ các lệnh gọi `.Normalized()` trong `Chains`, `ResolveSpans`, `MapToChain`, `FollowLeader`, `PlaceAtNodes`, v.v. bằng `.SafeNormalized()` kết hợp kiểm tra độ dài an toàn (`LengthSquared > 1e-12`).
  - Trong `Chains(IsoResult r)`: Lọc trước danh sách `validSegments = r.Segments.Where(s => s.A.DistanceTo(s.B) >= 1e-3)` để đồ thị chuỗi chỉ duyệt qua các đoạn có kích thước thực tế.

## Hệ quả & Lợi ích

- **Triệt tiêu hoàn toàn lỗi crash véc-tơ không**: Pipeline xử lý isometric miễn nhiễm 100% với các đoạn suy biến và các nét rác từ file PDF hoặc bản vẽ lỗi của bên thứ ba.
- **Dựng 3D thông suốt từ PDF**: Lệnh `PA_ISO` hoàn tất quá trình trích xuất và dựng đồ thị 3D cho bản vẽ PDF, cho phép `PA_BUILD` dựng đầy đủ toàn bộ tuyến ống, phụ kiện và bích mà không cần người dùng phải chỉnh sửa CAD thủ công.
- **Bảo toàn dữ liệu tính toán**: Tổng chiều dài và phân bổ kích thước theo dải gióng không còn bị chia sai lệch bởi các đoạn rác có chiều dài bằng 0.
