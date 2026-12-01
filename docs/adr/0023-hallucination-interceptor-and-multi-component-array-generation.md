# ADR-23: Hallucination Interceptor and Multi-component Array Generation (Bộ Chặn Ảo Giác và Sinh Mảng Cấu Kiện Cách Đều)

## Bối cảnh và Thách thức

Khi kỹ sư yêu cầu AI Agent vẽ các cấu kiện CAD (ví dụ: *"Vẽ lại cho tôi 3 con valve 3D cách nhau 3m"* hoặc *"Vẽ cho tôi một gate valve 3D"*), hệ thống ghi nhận một lỗi nghiêm trọng:
1. **Ảo giác thao tác (Hallucinated Execution)**: Mô hình ngôn ngữ (đặc biệt là các mô hình nhỏ/nhanh như `upstage/solar-mini4:free`) tự sinh văn bản trả lời: *"Đã vẽ thành công 1 gate valve 3D... Bạn có thể nhấn Esc để hủy chọn..."* ngay tại Bước 1 với `toolCalls: 0`.
2. **AutoCAD không nhận được lệnh**: Vì không có bất kỳ lệnh gọi công cụ `cad_propose_mutation` nào được phát sinh, tiến trình AutoCAD không thực thi thao tác nào, dẫn đến trên màn hình CAD hoàn toàn trống trơn dù giao diện chat báo "đã vẽ thành công".
3. **Mô hình tiếp tục bắt chước mẫu câu trả lời trong lịch sử**: Khi lịch sử hội thoại có các câu trả lời dạng "Đã vẽ...", mô hình suy diễn rằng đây là dạng đối thoại văn bản đơn thuần và bỏ qua cơ chế gọi công cụ (Function Calling / Tool Calling).
4. **Vẽ mảng nhiều cấu kiện**: Khi người dùng yêu cầu vẽ nhiều đối tượng cách nhau một khoảng nhất định, Agent cần biết cách tính toán tọa độ tịnh tiến cho từng đối tượng trong cùng một đề xuất `cad_propose_mutation` có mảng `operations` gồm nhiều phần tử.

## Quyết định Thiết kế (Decisions)

### 1. Bộ Chặn Ảo Giác trong Vòng lặp Agent (Hallucination Interceptor)
- Trong `AgentLoop.cs`, tại thời điểm kết thúc một lượt gọi LLM (`CompleteAsync`):
  - Nếu mô hình trả về `toolCalls.Count == 0` (kết thúc bằng văn bản thuần túy):
  - Hệ thống kiểm tra hai điều kiện:
    1. Yêu cầu của người dùng thể hiện ý định can thiệp đồ họa (`IsMutationIntent`): chứa các từ khóa vẽ, tạo, thêm, vẽ lại, nâng cấp 3D, chuyển sang 3D cho các cấu kiện ống, van, bích, co, tê, bơm.
    2. Nội dung trả lời của mô hình chứa các mẫu câu khẳng định đã vẽ (`LooksLikeHallucinatedCompletion`): như "đã vẽ", "đã tạo", "đã chuyển", "đã nâng cấp", "thành công".
  - **Hành động can thiệp**: Hệ thống **không** kết thúc phiên mà ngay lập tức kích hoạt phản hồi chấn chỉnh (Correction Turn):
    `"CẢNH BÁO HỆ THỐNG: Bạn chưa gọi bất kỳ công cụ nào! Trên AutoCAD chưa có đối tượng nào được vẽ hay tạo cả. Bạn BẮT BUỘC PHẢI GỌI CÔNG CỤ 'cad_propose_mutation' với auto_apply=true ngay bây giờ để thực hiện yêu cầu này lên bản vẽ CAD!"`
  - Vòng lặp tự động chuyển sang Bước 2, buộc mô hình phải phát sinh lệnh gọi `cad_propose_mutation` thật.

### 2. Luật Sắt Cưỡng Chế Công Cụ (Strict Negative Constraint in Prompt)
- Bổ sung quy tắc bắt buộc vào đầu `SystemPrompt`:
  - Mọi yêu cầu vẽ/tạo cấu kiện **bắt buộc** phải thông qua `cad_propose_mutation` (hoặc `cad_build_3d`) với `auto_apply=true`.
  - Nghiêm cấm tuyệt đối việc trả lời bằng văn bản là "Đã vẽ..." khi chưa nhận được kết quả thực thi từ công cụ.

### 3. Quy Tắc Sinh Mảng Cấu Kiện Cách Đều (Multi-component Array Generation)
- Hướng dẫn rõ trong System Prompt:
  - Khi người dùng yêu cầu vẽ $N$ cấu kiện cách nhau khoảng cách $D$ (ví dụ: 3 van cách nhau 3m):
  - Agent tính toán tọa độ cho từng phần tử: $X_0, X_1 = X_0 + D, X_2 = X_0 + 2D, \dots$
  - Gom toàn bộ $N$ thao tác vào danh sách `operations` của một đề xuất `cad_propose_mutation` duy nhất với `auto_apply=true`.

## Hệ quả & Lợi ích

- **100% Loại bỏ ảo giác nói mồm không vẽ**: Không bao giờ xảy ra tình trạng giao diện chat báo vẽ thành công mà trên AutoCAD không có hình.
- **Tính tự phục hồi cao (Self-healing Loop)**: Ngay cả khi mô hình LLM ban đầu có xu hướng trả lời tắt, bộ chặn sẽ nhắc nhở và ép LLM gọi công cụ ở bước kế tiếp.
- **Vẽ hàng loạt cấu kiện chính xác**: Hỗ trợ vẽ nhiều van, phụ kiện thẳng hàng hoặc song song cách đều nhau chỉ trong 1 câu lệnh của người dùng.
