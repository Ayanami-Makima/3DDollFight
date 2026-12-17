#pragma once

// Local, volatile ring only. The F2 recorder in the game reads the slot named
// by the exact body packet it rendered. No second reader opens the camera.
class RecordDepthRing {
    static constexpr unsigned Pixels = 640 * 480, Slots = 8;
    struct Slot {
        volatile LONG64 published;
        int64_t qpc;
        int32_t depthIndex, sourceFrame;
        int64_t reserved;
        uint16_t mm[Pixels];
    };
    static_assert(sizeof(Slot) == 32 + Pixels * 2, "Keep the C# depth layout in sync");
    HANDLE mapping = nullptr;
    Slot* slots = nullptr;
public:
    ~RecordDepthRing() {
        if (slots) UnmapViewOfFile(slots);
        if (mapping) CloseHandle(mapping);
    }
    void open(const std::string& session) {
        auto name = "Local\\DollFightDepth_" + session;
        mapping = CreateFileMappingA(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0,
                                     static_cast<DWORD>(Slots * sizeof(Slot)), name.c_str());
        if (mapping && GetLastError() != ERROR_ALREADY_EXISTS)
            slots = static_cast<Slot*>(MapViewOfFile(mapping, FILE_MAP_WRITE, 0, 0, Slots * sizeof(Slot)));
        if (!slots) std::cerr << "F2: depth buffer unavailable, recording skeleton only.\n";
    }
    void publish(astra_reader_frame_t frame, int64_t sequence, int sourceFrame) {
        if (!slots) return;
        astra_depthframe_t depth = nullptr;
        astra_image_metadata_t shape{};
        int16_t* values = nullptr;
        uint32_t bytes = 0;
        if (astra_frame_get_depthframe(frame, &depth) != ASTRA_STATUS_SUCCESS ||
            astra_depthframe_get_metadata(depth, &shape) != ASTRA_STATUS_SUCCESS ||
            shape.width != 640 || shape.height != 480 ||
            astra_depthframe_get_data_ptr(depth, &values, &bytes) != ASTRA_STATUS_SUCCESS ||
            !values || bytes < Pixels * 2) return;
        LARGE_INTEGER at{};
        QueryPerformanceCounter(&at);
        astra_frame_index_t depthIndex = -1;
        astra_depthframe_get_frameindex(depth, &depthIndex);
        Slot& slot = slots[sequence % Slots];
        InterlockedExchange64(&slot.published, 0);
        slot.qpc = at.QuadPart;
        slot.depthIndex = depthIndex;
        slot.sourceFrame = sourceFrame;
        std::memcpy(slot.mm, values, Pixels * 2);
        InterlockedExchange64(&slot.published, sequence + 1);
    }
};
