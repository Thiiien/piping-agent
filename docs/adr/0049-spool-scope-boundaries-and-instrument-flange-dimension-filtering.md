# ADR-0049: Ranh Giới Phạm Vi Tuyến Ống (Scope Boundaries) Và Lọc Kích Thước Thẻ Thiết Bị, Áp Lực Bích, Ty Van

## Trạng Thái
Đã chấp thuận (Accepted)

## Bối Cảnh
Trong quá trình dựng tự động mô hình 3D từ các bản vẽ Isometric mẫu (`PDF` và `CONTAINER 1`), xuất hiện một số vấn đề khiến mô hình 3D dựng sai hoặc xuất hiện vật thể lạ:
1. **Quét Thiết Bị Giả (False Equipment Solids)**: Bản vẽ tuyến ống isometric (như `0.5_T-GHe-002-S6J5-N_SH2-Model`) chứa các thẻ đồng hồ đo áp (như `PG-2102`, `100A-V01`). Bộ quét cũ nhầm lẫn các thẻ thiết bị đo lường này với thiết bị cơ nhiệt lớn (Equipment như bồn, tháp, bơm), tự động sinh ra hai khối trụ xanh khổng lồ (Equipment cylinders) chèn thẳng vào bản vẽ 3D.
2. **Kích Thước Ống Bị Nhiễm Thẻ Thiết Bị Và Cấp Áp Lực Bích**: Chuỗi ký tự đo lường như `335-PT-0505`, `335-KV-0509`, `335-TP-C08`, cấp áp lực mặt bích `14"RFFE 300#`, và ghi chú hướng ty van `STEM WEST 61` bị tách thành các số `505`, `509`, `300`, `61` và gán nhầm làm chiều dài các đoạn ống con, làm lệch sai toạ độ và sai lệch khép kín.
3. **Mất Kích Thước Toàn Tuyến (Span Dimensions) Khi Chia Nhánh Theo Cỡ (DN Splitting)**: Kích thước bao (ví dụ `3605` mm trên tuyến 250A) bắc qua côn thu bị mất do chuỗi hình học bị cắt vụn theo DN trước khi gán kích thước.
4. **Không Lan Truyền Cao Độ Ngang (Horizontal Elevation Propagation)**: Điểm cao độ ghi tại mặt bích `FL +5605` không tự động truyền dọc theo các đoạn ống nằm ngang (trục Đông, Bắc) tới co trên cùng, dẫn đến sai lệch cao độ co 142.5 mm.
5. **Ranh Giới Phân Chia Phạm Vi Công Việc (Scope Break)**: Điểm đấu nối tiếp `SEE ISO 335-WG-157 AREA: 335A01 SCOPE: BY DIG` có ghi chú phân chia phạm vi (`SCOPE: BY DIG`, `SCOPE: BY CUS`). Toạ độ neo thuộc về bản vẽ của nhà thầu bên ngoài sau khúc ngoặt, không phải của ống trong phạm vi bản vẽ hiện tại.

## Quyết Định
1. **Khử Thiết Bị Giả Trong Tuyến Isometric (`ScanEquipmentAndInstruments`)**:
   - Trên bản vẽ isometric gia công ống, các thẻ thiết bị đo lường (`PG`, `PT`, `TT`...) và điểm tie-in được ghi nhận vào `r.Notes` / siêu dữ liệu để hiển thị thông tin, không khởi tạo đối tượng `Equipment` vào `model.Equipment`. Khối trụ thiết bị giả hoàn toàn bị triệt tiêu.
2. **Bộ Lọc Kích Thước Nhiễm Thẻ, Áp Lực Và Ty Van (`AssignDimensions`)**:
   - Thêm quy tắc lọc phủ đầu cho các số đứng cạnh tiền tố thẻ thiết bị (`PT`, `TT`, `PI`, `TI`, `PG`, `KV`, `XV`, `FT`, `LT`, `PSV`, `MOV`, `AOV`, `TP`).
   - Lọc bỏ cấp áp lực mặt bích (`RFFE`, `FFFE`, `RTJ`, `WN`, `RF`, `FF`, `CLASS`, `LBS`, `#`).
   - Lọc bỏ chỉ dẫn hướng ty van (`STEM WEST`, `STEM NORTH`...).
3. **Tách Rời Chuỗi Hình Học Khỏi Chia Cỡ DN Khi Gán Kích Thước (`Chains(r, splitOnDn: false)`)**:
   - Khi tìm đường dóng kích thước (`MapToChain`, `ResolveSpans`), giữ nguyên tính liên tục của tuyến hình học không bị bẻ vụn bởi côn thu. Chỉ chia tách DN khi sinh các phân đoạn cắt ống trong mô hình 3D.
4. **Lan Truyền Cao Độ Ngang Tự Động (`ReadElevations`)**:
   - Triển khai vòng lặp lan truyền ràng buộc cao độ qua các đoạn ống nằm ngang (`Axis == IsoAxis.East || Axis == IsoAxis.North`), đảm bảo toàn bộ tim ống trên cùng mặt bằng ngang có cao độ đồng nhất.
5. **Nhận Diện Ranh Giới Phạm Vi Công Việc (`ReadAnchors` & `IsoExtraction`)**:
   - Nhận diện các ghi chú `SCOPE: BY (DIG|CUS|CUSTOMER|OTHERS|VENDOR)` tại các neo đấu nối. Ghi nhận neo thuộc phạm vi ngoài, bảo toàn hình học đầu bích của bản vẽ hiện tại và thông báo trạng thái ranh giới rõ ràng.

## Hệ Quả
- **100% Không Còn Thiết Bị Giả**: Bản vẽ `0.5_T-GHe-002-S6J5-N_SH2-Model` và toàn bộ 17 bản vẽ mẫu đạt `Equipment = 0`.
- **Độ Kín Tuyến Hoàn Hảo**: `0.5_T-GHe-004-S6G3-N-Model` giảm từ 11 cổng hở (rời rạc) xuống đúng 3 cổng hở tận cùng của tuyến; 13 mối nối tự động khớp kín 100%.
- **Khép Kín Sai Số 0 mm**: Bản vẽ `335-PA-286` đạt sai số 0 mm tại cả 3 điểm kiểm tra hình học; điểm ranh giới `SCOPE: BY DIG` được ghi nhận đúng chuẩn kỹ thuật đường ống.
- **Tương Thích Tuyệt Đối**: Toàn bộ 376 test case trên 5 project kiểm thử (`Core.Tests`, `Iso.Tests`, `Architecture.Tests`, `Agent.Tests`, `Dxf.Tests`) vượt qua 100%.
