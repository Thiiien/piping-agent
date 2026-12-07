# ADR-0056: Nạp Tài liệu Nguồn & Quản lý Thư viện Catalog / PMS Đa tầng

- **Status:** accepted
- **Ngày:** 2026-12-02

## Bối cảnh

Sau ADR-0055, dữ liệu quy cách (`PMS`), kích thước (`Catalog`) và khuôn hình học (`Shape Recipe`) đã được tách hoàn toàn ra khỏi mã nguồn dưới dạng các tệp JSON phân tầng. Tuy nhiên trong thực tế vận hành:
1. Kỹ sư CAD cần nơi cập nhật rõ ràng ngoài thư mục cài đặt (để không bị mất khi nâng cấp phiên bản) cùng tài liệu hướng dẫn và JSON Schema để tránh sai cú pháp.
2. Ngoài tệp `.json` chuẩn, người dùng thường nhận **tài liệu nguồn** dạng `.csv`, `.xlsx`, `.pdf` (vector text) hoặc `.md` từ hãng thiết bị / bảng PMS dự án.
3. Trước đó tồn tại sự không đồng bộ: `pack_bundle.ps1` chưa đóng gói `pms/` và `shapes/`, các tiến trình phụ (`AgentHost`, `McpServer`, `Cli`) chỉ nạp `catalog` mặc định cạnh DLL chứ chưa nạp các tầng người dùng và `pms`/`shapes`, đồng thời thiếu cơ chế nạp nóng (hot-reload) không cần tắt mở lại AutoCAD.

## Quyết định

1. **Bốn `Library Layer` thống nhất ở mọi host (`AutoCAD`, `AgentHost`, `McpServer`, `Cli`)**:
   - Thứ tự ưu tiên tăng dần: `Default` (cạnh binary) → `Company` (`%PROGRAMDATA%\PipingAgent\`) → `Workstation` (`%LOCALAPPDATA%\PipingAgent\`) → `Project` (cạnh file bản vẽ `.dwg`).
   - Thư mục Catalog chấp nhận cả hai tên `catalog/` và `catalogs/` ở tầng công ty, cá nhân và dự án để tránh nhầm lẫn; `pms/` và `shapes/` dùng thống nhất một tên.
   - Sửa `build/pack_bundle.ps1` đóng gói đủ `pms`, `shapes`, `schemas` và tài liệu hướng dẫn.

2. **Luồng nạp `Source Document` kiểu Hybrid + Xem trước xác nhận (Staging Preview)**:
   - **Nhánh offline 100% (không cần AI)**: `.json` đúng schema, `.csv`/`.tsv`, và `.xlsx` bảng có cấu trúc (đọc OpenXML bằng `System.IO.Compression` + `System.Xml.Linq`, không thêm phụ thuộc bên thứ ba). Có tính năng xuất tệp `.csv`/`.xlsx` mẫu kèm tự động quy đổi `inch`/`NPS` → `mm`/`DN` có ghi chú.
   - **Nhánh AI + `PdfPig` (khi có kết nối LLM)**: đọc văn bản vector từ `.pdf` (hỗ trợ chọn khoảng trang hoặc lọc trang có bảng, phát hiện và báo lỗi rõ với PDF scan ảnh) hoặc `.md` tự do để trích xuất ra JSON chuẩn `Catalog` / `PMS`.
   - Mọi dữ liệu trích xuất từ tài liệu thô mặc định gắn `verified: false`, metadata nguồn gốc, và phải đi qua bước **Xem trước (Preview)** xác nhận của kỹ sư trước khi ghi xuống thư mục tầng đã chọn.

3. **Manifest tùy chọn & Không khóa cứng chép tay**:
   - Giao diện **Thư viện** (`PA_PANEL` / `PA_LIBRARY` / `PA_SETTINGS`) sử dụng `library-manifest.json` (tùy chọn) để bật/tắt/gỡ và lưu nguồn file gốc.
   - Bất kỳ tệp `.json` nào người dùng chép tay trực tiếp vào thư mục tầng đều được tự động phát hiện và nạp mặc định không phụ thuộc manifest.
   - Sau khi lưu hoặc bật/tắt, toàn bộ cache trên `SessionManager` / `DocumentSession` và cầu nối Agent/MCP được làm mới ngay lập tức (hot-reload).

## Các phương án đã cân nhắc

- **Chỉ hỗ trợ sửa tay file `.json` trong `%LOCALAPPDATA%`**: Dễ làm nhưng đòi hỏi kỹ sư CAD tự chuyển đổi dữ liệu từ PDF/Excel, dễ sai định dạng và thiếu bước xem trước.
- **Ép mọi thao tác nạp đều gọi AI LLM**: Tốn chi phí và không dùng được trong môi trường nội bộ offline khi người dùng chỉ có file CSV/Excel chuẩn cột hoặc JSON.
- **Bắt buộc đăng ký mọi file trong `library-manifest.json`**: Gây bất tiện cho kỹ sư quen sao chép nhanh file `.json` giữa các máy.

## Hệ quả

- Cần duy trì JSON Schema (`schemas/catalog-1.0.json`, `schemas/pms-1.0.json`, `schemas/shape-1.0.json`) và tài liệu hướng dẫn người dùng `docs/HUONG_DAN_CATALOG_VA_SPEC.md` đồng bộ với cấu trúc deserialization trong `PipingAgent.Core`.
- Mọi host ngoài AutoCAD (`AgentHost`, `McpServer`, `Cli`) cần dùng chung hàm nạp đa tầng từ `PipingAgent.Hosting` (`LibraryLayers`) thay vì tự gộp đường dẫn cục bộ.
