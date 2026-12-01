# ADR-22: Multi-turn Conversation History and Session Action Memory (Lịch sử Hội thoại Nhiều lượt và Bộ nhớ Thao tác Phiên)

## Bối cảnh và Thách thức

Trong giao diện AutoCAD Palette của Piping Agent, kỹ sư trao đổi tương tác với AI Agent qua nhiều lượt liên tiếp:
1. *"Vẽ cho tôi một van cổng DN100"* -> Agent tạo van.
2. *"Chuyển đối tượng đó từ 2D thành 3D"* -> Agent cần biết "đối tượng đó" là van vừa tạo.
3. *"Vẽ thêm một con valve nữa cách con valve đầu 5m"* -> Agent cần biết "con valve đầu" có tọa độ, kích thước, và hướng như thế nào.

Tuy nhiên, kiến trúc trước đây gặp hạn chế cốt tử:
1. **Thực thi đơn lượt (Stateless Single-turn Request)**: Mỗi lần người dùng gửi câu hỏi, hệ thống gửi một yêu cầu `SessionRequest` chỉ chứa duy nhất câu hỏi hiện tại (`Question`) và ngữ cảnh tĩnh (`Context`). Toàn bộ lịch sử tin nhắn trước đó không hề được chuyển sang `AgentLoop`.
2. **Mất trí nhớ ngữ cảnh (Context Amnesia)**: LLM nhận prompt hoàn toàn mới tinh không có bất kỳ ký ức nào về các lượt đàm thoại trước, dẫn đến việc không thể giải mã các đại từ chỉ định hoặc tham chiếu ngữ cảnh ("đối tượng đó", "con valve đầu", "nối tiếp đoạn ống vừa vẽ").
3. **Thiếu liên kết thực thể vừa thao tác (Missing Action Memory)**: Dù bản vẽ đã có thực thể mới trong cơ sở dữ liệu CAD, Agent không được thông báo tóm tắt về các hành động vừa thực hiện trong phiên hiện tại, buộc phải đoán mò hoặc quét mù toàn bộ bản vẽ.

## Quyết định Thiết kế (Decisions)

### 1. Truyền Lịch sử Hội thoại Nhiều lượt (Multi-turn Chat History)
- Mở rộng cấu trúc `SessionRequest` bổ sung trường `History`: danh sách `ChatMessageDto` gồm `Role` (`user` hoặc `assistant`) và `Content`.
- Trong `AgentLoop.cs`, khi xây dựng danh sách `messages` cho LLM:
  - `system`: Lời nhắc hệ thống (System Prompt) và quy tắc kỹ thuật.
  - `system`: Ngữ cảnh bản vẽ và bộ nhớ thao tác phiên.
  - `history`: Từng cặp thông điệp `user` và `assistant` trước đó theo đúng thứ tự thời gian.
  - `user`: Câu hỏi mới nhất của người dùng (`Question`).

### 2. Cửa sổ Trượt và Tinh giản Lịch sử (Sliding Window & History Compaction)
- Trong `PanelViewModel.cs`, danh sách `ChatMessages` lưu trữ toàn bộ các sự kiện UI (bao gồm các bước gọi công cụ MCP `event.step`, thông báo hệ thống, lỗi kết nối).
- Khi trích xuất lịch sử gửi sang `AgentHost`, hệ thống áp dụng cơ chế lọc tinh giản:
  - Chỉ giữ lại các tin nhắn người dùng (`user`) và phản hồi kết luận của trợ lý (`agent` / `assistant`).
  - Áp dụng cửa sổ trượt (Sliding Window) giữ lại tối đa **10 lượt trao đổi gần nhất** (5 cặp User-Assistant), ngăn chặn triệt để tình trạng tràn cửa sổ ngữ cảnh (Context Window Overflow) và tiết kiệm token.

### 3. Bộ nhớ Thao tác Thực thể Phiên (Session Action Memory / Recent Entity Ledger)
- Trong `DocumentSession.cs`, thiết lập danh sách `RecentActions` (giới hạn 10 thao tác gần nhất) ghi nhận mỗi khi `ApplyMutation` tạo hoặc sửa đổi thực thể:
  - `Handle`: Mã định danh CAD của thực thể.
  - `Kind`: Loại cấu kiện (`valve`, `flange`, `elbow`, `pipe`, `tee`).
  - `Subtype`: Kiểu phụ kiện chi tiết (`VALVE_GATE`, `FLG_WN`, `ELL90LR`, v.v.).
  - `Dn`: Kích thước danh định (mm).
  - `Center`: Tọa độ tâm đặt cấu kiện `(X, Y, Z)`.
  - `Layer`: Lớp CAD.
  - `Mode`: Chế độ `2D` hay `3D`.
- Bổ sung chuỗi tóm tắt `session.FormatRecentActions()` trực tiếp vào `sessionContext`. Giúp AI Agent tức thời biết được tọa độ và đặc tính của cấu kiện vừa vẽ để tính toán khoảng cách ("cách con valve đầu 5m") hoặc biến đổi sang 3D.

## Hệ quả & Lợi ích

- **Mạch hội thoại tự nhiên**: Người dùng có thể đàm thoại liên tục, sử dụng đại từ chỉ định tự nhiên như đang làm việc với một kỹ sư thật.
- **Tính toán chính xác tọa độ kế thừa**: Agent dễ dàng xác định vị trí của đối tượng trước đó để vẽ tiếp các cấu kiện tiếp giáp hoặc song song mà không cần người dùng nhập lại tọa độ CAD.
- **Tiết kiệm tài nguyên và bảo toàn tốc độ**: Lọc bỏ các tool call chi tiết giúp context ngắn gọn, tận dụng tối đa cơ chế Prompt Caching của các nhà cung cấp LLM hiện đại.
