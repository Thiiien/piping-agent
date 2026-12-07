# ADR 0043: Extended Piping Component Taxonomy and 3D Parametric Geometry

## Bối cảnh (Context)
Trong các hệ thống đường ống công nghiệp (Piping Engineering) theo tiêu chuẩn ASME B31.3 / B16.5 / B16.9 / B16.11 / B16.34 / JIS B2220 / DIN EN:
1. **Sự đa dạng của phụ kiện đường ống ngoài bộ cơ bản (Pipe, Elbow, Tee, Reducer, Valve, Flange)**:
   - Các bản vẽ đẳng cự (Isometric) và sơ đồ công nghệ P&ID thường xuyên xuất hiện các phụ kiện chuyên dụng:
     - **Bích mù số 8 (Spectacle Blind / Figure-8)** hoặc cặp đĩa mù/vành chêm (Spade & Spacer): Dùng để cách ly an toàn đường ống khi sửa chữa hoặc cô lập hệ thống.
     - **Mặt bích mù (Blind Flange / Blank Flange)**: Dùng để bịt kín đầu chờ mặt bích hoặc van chặn.
     - **Lọc rác chữ Y (Y-Strainer) / Lọc rác giỏ (Basket Strainer)**: Dùng để bảo vệ bơm, lưu lượng kế và van điều khiển.
     - **Rắc-co (Pipe Union)**: Dùng cho các tuyến ống nhỏ (thường $\le \text{DN } 50$) nối ren hoặc hàn lồng để tháo lắp không cần xoay ống.
     - **Khớp nối giãn nở (Expansion Joint / Bellows)**: Dùng để bù co giãn nhiệt và chống rung chấn.
     - **Nắp bịt hàn (Butt-Weld Cap)**: Chỏm cầu hàn giáp mối ASME B16.9 để bịt kín vĩnh viễn đầu ống.
     - **Các loại van đặc thù**: Van một chiều (`valve_check` - Check Valve, Non-Return) tuyệt đối không có ty van hay vô-lăng; Van bi công nghiệp (`valve_ball` - Ball Valve) dùng tay gạt ngang 90° (lever handle).
2. **Yêu cầu của người dùng**:
   - Rà soát toàn bộ hệ thống tiêu chuẩn kỹ thuật (Piping Spec, Bảng BOM, Catalog phụ kiện) để bổ sung nhận diện tự động và dựng hình học 3D chuẩn xác cho các đối tượng phụ kiện còn thiếu.
   - Tuyệt đối tuân thủ nguyên tắc không hard-code tên file hay tọa độ bản vẽ; toàn bộ logic phải mang tính tổng quát cho ngành kỹ nghệ đường ống.

## Quyết định (Decision)

### 1. Mở rộng Hệ Thống Nhận Diện Bảng Kê Vật Tư (BOM Component Classification)
Trong `src/PipingAgent.Iso/IsoBom.cs`, bổ sung quy tắc nhận diện từ khóa thông minh (case-insensitive keyword matching) cho các chủng loại phụ kiện:
- `spectacle_blind`: `SPECTACLE BLIND`, `FIG.8`, `FIGURE-8`, `SPADE`, `SPACER`, `BLANK`.
- `flange_blind`: `BLIND FLANGE`, `FLANGE, BLIND`, `BLIND, JIS`, `BLIND, ASME`.
- `strainer`: `STRAINER`, `Y-STRAINER`, `T-STRAINER`, `BASKET STRAINER`.
- `union`: `UNION`, `PIPE UNION`, `SCREWED UNION`, `SOCKET WELD UNION`.
- `expansion_joint`: `EXPANSION JOINT`, `BELLOWS`, `FLEXIBLE HOSE`, `FLEX HOSE`.
- `cap`: `CAP,`, `CAP `, `END CAP`, `PIPE CAP`.
- `valve_check`: `CHECK VALVE`, `NON-RETURN VALVE`, `SWING CHECK`, `DUAL PLATE CHECK`.
- `valve_ball`: `BALL VALVE`, `2-WAY BALL`, `3-WAY BALL`.

### 2. Tính toán Cổng và Kích Thước Lắp Ráp (Assembly Ports & Dimensions)
- Trong `src/PipingAgent.Core/Build/BuildPlanExtras.cs`:
  - `flange_blind`: Chiều dài lấy theo chiều dày mặt bích $T$ từ catalog (`ASME-B16.5` / `JIS-B2220`).
  - `spectacle_blind`: Chiều dày đĩa $T$ kẹp giữa hai mặt bích.
  - `strainer`: Chiều dài Face-to-Face $L$ chuẩn công nghiệp theo đường kính danh định DN.
  - `union`: Chiều dài rắc-co ren/hàn theo ASME B16.11 / MSS-SP-83.
  - `expansion_joint`: Chiều dài chuẩn của ống xếp nếp theo catalog nhà sản xuất.
- Trong `src/PipingAgent.Core/Build/BuildPorts.cs`:
  - Cấu kiện kết thúc tuyến như `flange_blind` và `cap` chỉ có 1 cổng kết nối (Single Face Port), không cho phép luồn ống xuyên qua đầu bịt.

### 3. Công Thức Hình Học Tham Số 3D AutoCAD (3D Parametric Solid Recipes)
Trong `src/PipingAgent.AutoCAD/Builder/AcadBuilder.cs`:
1. **`flange_blind`**:
   - Khối đĩa đặc đường kính $D$, chiều dày $T$, gờ Raised Face (RF) nhô cao $2 \text{ mm}$, vòng lỗ bu-lông bố trí trên đường tròn tâm lỗ (Bolt Circle $C$). Không có lỗ khoan rỗng thông tâm (Bore = 0).
2. **`spectacle_blind`**:
   - Đĩa kẹp phẳng mỏng kẹp giữa 2 mặt bích, kèm tai kẹp (ear/handle) chữ nhật nhô ra ngoài bán kính bích để công nhân nhận biết vị trí đóng/mở. Một bên khoét lỗ thông dòng hoặc bít kín tùy phân loại trạng thái.
3. **`strainer` (Lọc chữ Y)**:
   - Thân ống chính thẳng có 2 mặt bích hai đầu (chiều dài $L$, đường kính $D$, chiều dày gờ $T$).
   - Nhánh giỏ lọc rác hợp góc $45^\circ$ với trục dòng chảy (`(axis * 0.7071 + dir * 0.7071)`).
   - Nắp tháo cặn (cleanout cap) hình trụ có gờ ở đáy nhánh nghiêng để xả rác và thay lưới lọc.
4. **`union` (Rắc-co)**:
   - Đai ốc trung tâm hình trụ lớn hoặc lục giác/bát giác (Nut OD $1.5 \times D_o$).
   - Hai cổ đệm thu hẹp (collar rings) áp vào thân ống hai đầu.
5. **`expansion_joint` (Khớp giãn nở Bellows)**:
   - Hai đầu bích hoặc gờ nối hàn.
   - Thân trụ đàn hồi bọc các vành gợn sóng lượn (corrugated rings) xếp cách đều nhau theo bước sóng.
6. **`cap` (Nắp bịt hàn chỏm cầu B16.9)**:
   - Phần thân trụ thẳng ngắn dài $0.4 \times L$ để gá mép hàn vát.
   - Đáy dập chỏm bán cầu bán kính $R = D_o / 2$ khớp mượt vào thân trụ.
7. **`valve_check` (Van một chiều)**:
   - Thân van đúc hai đầu bích, nắp ca-pô phẳng (flat bonnet cover) bắt bu-lông trên thân.
   - **Tuyệt đối không sinh trục van kéo dài và không sinh vô-lăng tròn**.
8. **`valve_ball` (Van bi công nghiệp)**:
   - Thân van thuôn gọn, cổ van ngắn, tay gạt đòn bẩy ngang phẳng (lever handle) nằm song song theo trục ống khi mở.

## Hệ quả (Consequences)
- **Ưu điểm**:
  - Hệ thống nhận diện mở rộng thành công bảng phân loại phụ kiện công nghiệp (Piping Taxonomy), hỗ trợ đầy đủ 14 nhóm thiết bị/phụ kiện phổ biến nhất trong các nhà máy lọc dầu, hóa chất, cấp thoát nước và khí nén.
  - Hình học 3D trong AutoCAD hiển thị trực quan và chính xác theo đặc tính vận hành: Kỹ sư nhìn vào mô hình nhận diện ngay van một chiều (nắp phẳng), van bi (tay gạt), van cổng/cầu (vô-lăng tròn), lọc Y (nhánh nghiêng $45^\circ$), bích mù số 8 (tai kẹp), nắp hàn chỏm cầu.
  - Toàn bộ **366/366 tests đều Passed** (bổ sung test kiểm thử phân loại taxonomy mới `Newly_Added_Component_Types_Classification`).
  - Đóng gói và phát hành plugin AutoCAD bundle mới nhất tới `%APPDATA%\Autodesk\ApplicationPlugins\PipingAgent.bundle`.
- **Hạn chế**:
  - Với các phụ kiện phi tiêu chuẩn (Specialty Items - SP), nếu bản vẽ không ghi mã hãng trong mô tả BOM, hệ thống sẽ sử dụng kích thước chuẩn hóa từ thư viện ASME B16.5 / B16.9 tương đương theo đường kính danh định DN.
  - **Đính chính đồng bộ (2026-12-01)**: Trong thực thi hiện tại (`BuildPlanExtras.cs`), chỉ `flange_blind` tra chiều dài/ĐK từ catalog mặt bích (`FLG_BL`) và `spectacle_blind` mượn OD từ `FLG_SO`; các mục `strainer`, `union`, `expansion_joint` dùng công thức tham số theo `Od`/`Dn` (chưa có bảng riêng trong `data/catalog/`). Đồng thời `IsoBom.Classify` bổ sung thêm `FIG.8`, `FIG-8`, `BLANK` cho `spectacle_blind` và ranh giới `\bRED\b` cho reducer.
