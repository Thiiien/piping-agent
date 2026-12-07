# Hướng dẫn cập nhật Catalog, Piping Spec (PMS) và Shape Recipe

Tài liệu này dành cho kỹ sư đường ống và quản trị BIM sử dụng Piping Agent để **bổ sung hoặc cập nhật** dữ liệu tiêu chuẩn kích thước (**Catalog**), quy cách tuyến ống (**Piping Spec / PMS**) và khuôn khối 3D (**Shape Recipe**) mà **không cần sửa mã nguồn** và **không bị mất khi nâng cấp plug-in**.

---

## 1. Phân biệt 3 loại dữ liệu

| Loại dữ liệu | Mục đích | Ví dụ | JSON Schema |
|---|---|---|---|
| **Catalog** | Kích thước hình học (`mm`) theo tiêu chuẩn chế tạo hoặc hãng: `OD`, bề dày, chiều dài, đường kính bích | `ASME-B16.5`, `ASME-B36.10`, `JIS-B2220`, `HY-LOK` | `schemas/catalog-1.0.json` |
| **Piping Spec (PMS)** | Bảng quy cách theo mã tuyến & dải `DN`: xác định vật liệu, `Rating`, `Schedule`, kiểu nối, phụ kiện rẽ nhánh (`BranchTable`) | `J041`, `J041B`, `A041`, `A071`, `S3B1`, `S3H3` | `schemas/pms-1.0.json` |
| **Shape Recipe** | Khuôn khối 3D tham số khai báo bằng các khối cơ bản (`cylinder`, `box`, `cone`, `sphere`, `ring`) | `sight_glass`, `steam_trap` | `schemas/shape-1.0.json` |

---

## 2. Người dùng đặt / cập nhật tài liệu ở đâu?

Phần mềm nạp đồng thời theo **4 tầng thư viện (`Library Layer`)** — tầng đứng sau **ghi đè/bổ sung theo từng khóa chi tiết** lên tầng đứng trước (không xóa phần còn lại):

| Thứ tự | Tầng (`Library Layer`) | Thư mục thực tế trên Windows | Khi nào dùng? |
|---|---|---|---|
| 1 | **Mặc định** *(đi kèm gói cài)* | `<Thư mục cài bundle>\catalog\` (hoặc `pms\`, `shapes\`) | Dữ liệu chuẩn đi kèm phần mềm. **Không nên sửa trực tiếp** vì sẽ bị ghi đè khi cài bản mới. |
| 2 | **Công ty** *(mọi user trên máy)* | `%PROGRAMDATA%\PipingAgent\catalogs\` (`pms\`, `shapes\`) | Quy chuẩn chung của phòng/công ty cài cho nhiều kỹ sư dùng chung máy. |
| 3 | **Cá nhân / Trạm** *(Khuyên dùng)* | `%LOCALAPPDATA%\PipingAgent\catalogs\` (`pms\`, `shapes\`) | Tài liệu bạn nạp thêm để dùng cho **mọi bản vẽ** mở trên máy của mình. |
| 4 | **Riêng dự án** *(Ưu tiên cao nhất)* | `<Thư mục chứa file .dwg>\catalogs\` (`pms\`, `shapes\`) | Spec hoặc catalog riêng chỉ áp dụng cho dự án trong thư mục `.dwg` đó. |

> **Lưu ý về tên thư mục**: Ở tầng Công ty, Cá nhân và Dự án, phần mềm chấp nhận **cả `catalogs\` lẫn `catalog\`**, cùng `pms\` và `shapes\`.

Mở nhanh đường dẫn cài đặt & nhật ký: trong AutoCAD gõ `PA_PANEL` → tab **Thư viện**, hoặc vào `PA_SETTINGS`, hoặc chạy `PA_LIBRARY`.

---

## 3. Cách 1 — Nạp tài liệu mới ngay trong AutoCAD (Khuyên dùng)

Mở `PA_PANEL` → chọn tab **Thư viện** (hoặc gõ lệnh `PA_LIBRARY`):

1. **Chọn tệp nguồn (`Source Document`)**: hỗ trợ các định dạng:
   - **`.json`**: chuẩn Catalog, PMS hoặc Shape → kiểm tra schema và xem tóm tắt → bấm **Lưu & Nạp nóng**.
   - **`.csv` / `.tsv` / `.xlsx` (bảng cột chuẩn)**: chạy **100% offline không cần AI**; bấm nút **Xuất file mẫu CSV/XLSX...** nếu cần khung cột chuẩn.
   - **`.pdf` (PDF có vector text) hoặc `.md` (Spec PMS / Catalog hãng tự do)**: chọn khoảng trang chứa bảng (vd. `12-18`, hoặc để trống để tự lọc trang có bảng), phần mềm trích văn bản qua `PdfPig` và dùng AI đã cấu hình để chuyển sang JSON chuẩn.
     - *Lưu ý*: nếu PDF là **ảnh scan không có lớp chữ**, phần mềm sẽ báo lỗi rõ ràng thay vì trả bảng rỗng (hãy chuyển sang Excel/CSV hoặc PDF vector text).
2. **Xem trước & Xác nhận (Staging Preview)**:
   - Kiểm tra số dòng đọc được, các dòng tự động quy đổi từ `inch`/`NPS` sang `mm`/`DN`, và các cảnh báo.
   - Tài liệu bóc từ nguồn bên ngoài tự động gắn `"verified": false` (vẫn tra cứu & dựng 3D bình thường kèm cảnh báo nguồn, **không bao giờ chặn vẽ**).
   - Có thể sửa nháp JSON trước khi lưu nếu cần tinh chỉnh.
3. **Chọn phạm vi & Lưu**:
   - Chọn lưu vào **Cá nhân (`%LOCALAPPDATA%`)**, **Riêng dự án (cạnh `.dwg`)** hoặc **Công ty (`%PROGRAMDATA%`)**.
   - Ngay khi bấm **Lưu & Nạp nóng**, phiên AutoCAD hiện tại, `AgentHost` (hỏi đáp AI `PA_ASK`) và `McpServer` đều tự động nhận dữ liệu mới ngay lập tức mà **không cần tắt mở lại AutoCAD**.

---

## 4. Cách 2 — Quản lý Bật/Tắt hoặc Chép tay tệp `.json`

- **Chép tay không cần UI**: Chỉ cần sao chép file `.json` đúng cấu trúc vào đúng thư mục ở Mục 2 rồi bấm nút **Nạp lại** trong tab **Thư viện** (hoặc mở lại bản vẽ). Phần mềm tự phát hiện mọi file `.json` trong thư mục, không bắt buộc qua UI.
- **Tạm tắt / Gỡ tài liệu**: Tab **Thư viện** liệt kê từng tệp đang nạp theo từng tầng; bạn có thể bỏ tick để tạm tắt (trạng thái lưu trong `library-manifest.json` tùy chọn cùng thư mục) hoặc xóa tệp do người dùng nạp.

### Ví dụ nhanh: Bổ sung Catalog mặt bích `600#` (`catalogs/custom-b16.5-600.json`)

```json
{
  "$schema": "./schemas/catalog-1.0.json",
  "schemaVersion": "1.0",
  "standard": "ASME-B16.5",
  "title": "Flange Class 600 custom",
  "units": "mm",
  "verified": false,
  "fittings": [
    {
      "type": "FLG_WN",
      "dn": 100,
      "rating": "600#",
      "endConnection": "RF",
      "dims": { "OD": 273.0, "tf": 38.1, "L": 102.0, "BC": 215.9, "N": 8, "hole": 25.4 }
    }
  ]
}
```

### Ví dụ nhanh: Thêm Piping Spec dự án `P901` (`pms/project-p901.json`)

```json
{
  "$schema": "./schemas/pms-1.0.json",
  "schemaVersion": "1.0",
  "title": "Project Spec P901",
  "classes": [
    {
      "spec": "P901",
      "description": "Carbon Steel 600# Process",
      "baseMaterial": "A106-B",
      "defaultRating": "600#",
      "branchTable": "T4",
      "items": [
        { "component": "pipe", "minDn": 15, "maxDn": 300, "material": "A53-B", "endConnection": "BE", "schedule": "80", "isDefault": true },
        { "component": "flange", "minDn": 15, "maxDn": 300, "rating": "600#", "endConnection": "RF", "shapeHint": "wn", "isDefault": true }
      ]
    }
  ]
}
```

---

## 5. Xử lý khi gặp cảnh báo hoặc thiếu dữ liệu

- Nếu nhập `Piping Spec` chưa có trong PMS hoặc thiếu cỡ `DN` trong Catalog: phần mềm **vẫn vẽ bằng kích thước dự phòng** và ghi dòng cảnh báo rõ lý do — không chặn quy trình thiết kế.
- Nếu cần chỉnh sửa trực tiếp từ AI hoặc lệnh, có thể ghi đè tham số tại chỗ (`override_dims`, `rating`, `schedule`, `spec`) qua trợ lý `PA_ASK`.
