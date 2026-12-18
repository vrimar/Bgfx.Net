#include <atomic>
#include <new>
#include <stdarg.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <bx/allocator.h>
#include <bx/debug.h>
#include <bx/file.h>
#include <bx/string.h>
#include <bimg/bimg.h>
#include <bgfx/bgfx.h>
#include <bgfx/c99/bgfx.h>
#include <bgfx/c99/bgfx_net.h>
#include <../src/config.h>

#include "bgfx_net_layout.g.h"

static_assert(sizeof(bgfx_callback_vtbl_t) == 13 * sizeof(void*), "bgfx_callback_vtbl_t changed size");

struct bgfx_net_callbacks_t
{
	void (*fatal)(const char* _filePath, uint16_t _line, int32_t _code, const char* _str);
	void (*trace)(const char* _filePath, uint16_t _line, const char* _text, uint32_t _length);
	void (*profiler_begin)(const char* _name, uint32_t _abgr, const char* _filePath, uint16_t _line, uint8_t _literal);
	void (*profiler_end)();
	uint32_t (*cache_read_size)(uint64_t _id);
	uint8_t (*cache_read)(uint64_t _id, void* _data, uint32_t _size);
	void (*cache_write)(uint64_t _id, const void* _data, uint32_t _size);
	void (*screen_shot)(const char* _filePath, uint32_t _width, uint32_t _height, uint32_t _pitch, int32_t _format, const void* _data, uint32_t _size, uint8_t _yflip);
	void (*capture_begin)(uint32_t _width, uint32_t _height, uint32_t _pitch, int32_t _format, uint8_t _yflip);
	void (*capture_end)();
	void (*capture_frame)(const void* _data, uint32_t _size);
	void (*parallel_for)(uint32_t _num, uint32_t _grain, void* _fn, void* _userData);
};

struct bgfx_net_host_buffer_t
{
	std::atomic<int32_t> refs;
	uint8_t padding[12];
};

static_assert(sizeof(bgfx_net_host_buffer_t) == 16, "host buffer data must stay 16-byte aligned");

static bgfx_net_callbacks_t s_callbacks;
static std::atomic<int32_t> s_deviceLost;

BGFX_C_API void bgfx_net_default_trace(const char* _filePath, uint16_t _line, const char* _text)
{
	char prefix[256];
	bx::snprintf(prefix, sizeof(prefix), "%s (%d): ", _filePath, _line);
	bx::debugOutput(prefix);
	bx::debugOutput(_text);
}

BGFX_C_API void bgfx_net_default_screen_shot(const char* _filePath, uint32_t _width, uint32_t _height, uint32_t _pitch, int32_t _format, const void* _data, uint32_t _size, uint8_t _yflip)
{
	if (_format < 0
	||  _format >= int32_t(bimg::TextureFormat::Count)
	||  bimg::isCompressed(bimg::TextureFormat::Enum(_format) )
	||  0 == _height
	||  _width  > UINT16_MAX
	||  _height > UINT16_MAX)
	{
		return;
	}

	const uint64_t rowSize = uint64_t(_width) * bimg::getBitsPerPixel(bimg::TextureFormat::Enum(_format) ) / 8;
	if (uint64_t(_pitch) < rowSize
	||  uint64_t(_pitch) * (_height - 1) + rowSize > _size)
	{
		return;
	}

	char filePath[bx::kMaxFilePath];
	if (bx::snprintf(filePath, sizeof(filePath), "%s.tga", _filePath) >= int32_t(sizeof(filePath) ) )
	{
		return;
	}

	bx::FileWriter writer;
	bx::Error err;
	if (!bx::open(&writer, filePath, false, &err) )
	{
		return;
	}

	const bimg::TextureFormat::Enum format = bimg::TextureFormat::Enum(_format);
	if (bimg::TextureFormat::RGBA8 == format)
	{
		bx::DefaultAllocator allocator;
		void* bgra = bx::alloc(&allocator, size_t(uint64_t(_pitch) * (_height - 1) + rowSize) );
		bimg::imageSwizzleBgra8(bgra, _pitch, _width, _height, _data, _pitch);
		bimg::imageWriteTga(&writer, _width, _height, _pitch, bgra, false, 0 != _yflip);
		bx::free(&allocator, bgra);
	}
	else if (bimg::TextureFormat::BGRA8 == format)
	{
		bimg::imageWriteTga(&writer, _width, _height, _pitch, _data, false, 0 != _yflip);
	}
	else
	{
		const bimg::UnpackFn unpack   = bimg::getUnpack(format);
		const bimg::PackFn   pack     = bimg::getPack(bimg::TextureFormat::BGRA8);
		const uint32_t       dstBpp   = bimg::getBitsPerPixel(bimg::TextureFormat::BGRA8);
		const uint32_t       dstPitch = _width * dstBpp / 8;
		const uint64_t       dstSize  = uint64_t(dstPitch) * _height;
		if (NULL != unpack
		&&  NULL != pack
		&&  dstSize <= INT32_MAX)
		{
			bx::DefaultAllocator allocator;
			void* dst = bx::alloc(&allocator, size_t(dstSize) );
			bimg::imageConvert(dst, dstBpp, pack, _data, bimg::getBitsPerPixel(format), unpack, _width, _height, 1, _pitch, dstPitch);
			bimg::imageWriteTga(&writer, _width, _height, dstPitch, dst, false, 0 != _yflip);
			bx::free(&allocator, dst);
		}
	}

	bx::close(&writer);
}

BGFX_C_API void bgfx_net_default_fatal(const char* _filePath, uint16_t _line, int32_t _code, const char* _str)
{
	char text[1024];
	bx::snprintf(text, sizeof(text), "BGFX FATAL 0x%08x: %s\n", _code, _str);
	bgfx_net_default_trace(_filePath, _line, text);
}

static void netFatal(bgfx_callback_interface_t*, const char* _filePath, uint16_t _line, bgfx_fatal_t _code, const char* _str)
{
	if (NULL != s_callbacks.fatal)
	{
		s_callbacks.fatal(_filePath, _line, int32_t(_code), _str);
	}
	else
	{
		bgfx_net_default_fatal(_filePath, _line, int32_t(_code), _str);
	}

	if (BGFX_FATAL_DEVICE_LOST == _code)
	{
		s_deviceLost.store(1);
		return;
	}

	if (BGFX_FATAL_DEBUG_CHECK != _code)
	{
		abort();
	}
}

static void netTraceVargs(bgfx_callback_interface_t*, const char* _filePath, uint16_t _line, const char* _format, va_list _argList)
{
	char stack[1024];
	va_list copy;
	va_copy(copy, _argList);
	const int32_t len = bx::vsnprintf(stack, sizeof(stack), _format, _argList);
	char* text = stack;
	if (len >= int32_t(sizeof(stack) ) )
	{
		text = (char*)malloc(size_t(len) + 1);
		if (NULL != text)
		{
			bx::vsnprintf(text, len + 1, _format, copy);
		}
	}

	va_end(copy);

	if (NULL != text && len >= 0)
	{
		if (NULL != s_callbacks.trace)
		{
			s_callbacks.trace(_filePath, _line, text, uint32_t(len) );
		}
		else
		{
			bgfx_net_default_trace(_filePath, _line, text);
		}
	}

	if (text != stack)
	{
		free(text);
	}
}

static void netProfilerBegin(bgfx_callback_interface_t*, const char* _name, uint32_t _abgr, const char* _filePath, uint16_t _line)
{
	if (NULL != s_callbacks.profiler_begin)
	{
		s_callbacks.profiler_begin(_name, _abgr, _filePath, _line, 0);
	}
}

static void netProfilerBeginLiteral(bgfx_callback_interface_t*, const char* _name, uint32_t _abgr, const char* _filePath, uint16_t _line)
{
	if (NULL != s_callbacks.profiler_begin)
	{
		s_callbacks.profiler_begin(_name, _abgr, _filePath, _line, 1);
	}
}

static void netProfilerEnd(bgfx_callback_interface_t*)
{
	if (NULL != s_callbacks.profiler_end)
	{
		s_callbacks.profiler_end();
	}
}

static uint32_t netCacheReadSize(bgfx_callback_interface_t*, uint64_t _id)
{
	return NULL != s_callbacks.cache_read_size ? s_callbacks.cache_read_size(_id) : 0;
}

static bool netCacheRead(bgfx_callback_interface_t*, uint64_t _id, void* _data, uint32_t _size)
{
	return NULL != s_callbacks.cache_read && 0 != s_callbacks.cache_read(_id, _data, _size);
}

static void netCacheWrite(bgfx_callback_interface_t*, uint64_t _id, const void* _data, uint32_t _size)
{
	if (NULL != s_callbacks.cache_write)
	{
		s_callbacks.cache_write(_id, _data, _size);
	}
}

static void netScreenShot(bgfx_callback_interface_t*, const char* _filePath, uint32_t _width, uint32_t _height, uint32_t _pitch, bgfx_texture_format_t _format, const void* _data, uint32_t _size, bool _yflip)
{
	if (NULL != s_callbacks.screen_shot)
	{
		s_callbacks.screen_shot(_filePath, _width, _height, _pitch, int32_t(_format), _data, _size, _yflip);
	}
	else
	{
		bgfx_net_default_screen_shot(_filePath, _width, _height, _pitch, int32_t(_format), _data, _size, _yflip);
	}
}

static void netCaptureBegin(bgfx_callback_interface_t*, uint32_t _width, uint32_t _height, uint32_t _pitch, bgfx_texture_format_t _format, bool _yflip)
{
	if (NULL != s_callbacks.capture_begin)
	{
		s_callbacks.capture_begin(_width, _height, _pitch, int32_t(_format), _yflip);
	}
}

static void netCaptureEnd(bgfx_callback_interface_t*)
{
	if (NULL != s_callbacks.capture_end)
	{
		s_callbacks.capture_end();
	}
}

static void netCaptureFrame(bgfx_callback_interface_t*, const void* _data, uint32_t _size)
{
	if (NULL != s_callbacks.capture_frame)
	{
		s_callbacks.capture_frame(_data, _size);
	}
}

static void netParallelFor(bgfx_callback_interface_t*, uint32_t _num, uint32_t _grain, bgfx_job_fn_t _fn, void* _userData)
{
	s_callbacks.parallel_for(_num, _grain, (void*)_fn, _userData);
}

static bgfx_callback_vtbl_t s_vtbl =
{
	.fatal                  = netFatal,
	.trace_vargs            = netTraceVargs,
	.profiler_begin         = netProfilerBegin,
	.profiler_begin_literal = netProfilerBeginLiteral,
	.profiler_end           = netProfilerEnd,
	.cache_read_size        = netCacheReadSize,
	.cache_read             = netCacheRead,
	.cache_write            = netCacheWrite,
	.screen_shot            = netScreenShot,
	.capture_begin          = netCaptureBegin,
	.capture_end            = netCaptureEnd,
	.capture_frame          = netCaptureFrame,
	.parallel_for           = NULL,
};

static bgfx_callback_interface_t s_interface = { &s_vtbl };

BGFX_C_API bgfx_callback_interface_t* bgfx_net_callbacks(const bgfx_net_callbacks_t* _callbacks)
{
	if (NULL == _callbacks)
	{
		memset(&s_callbacks, 0, sizeof(s_callbacks) );
	}
	else
	{
		s_callbacks = *_callbacks;
	}

	s_deviceLost.store(0);
	s_vtbl.parallel_for = NULL != s_callbacks.parallel_for ? netParallelFor : NULL;
	return &s_interface;
}

BGFX_C_API int32_t bgfx_net_take_device_lost()
{
	return s_deviceLost.exchange(0);
}

BGFX_C_API void* bgfx_net_host_buffer_alloc(uint32_t _size)
{
	void* block = malloc(sizeof(bgfx_net_host_buffer_t) + size_t(_size) );
	if (NULL == block)
	{
		return NULL;
	}

	bgfx_net_host_buffer_t* header = new (block) bgfx_net_host_buffer_t;
	header->refs.store(1);
	return header;
}

BGFX_C_API void* bgfx_net_host_buffer_data(void* _header)
{
	return (bgfx_net_host_buffer_t*)_header + 1;
}

BGFX_C_API void bgfx_net_host_buffer_retain(void* _header)
{
	( (bgfx_net_host_buffer_t*)_header)->refs.fetch_add(1);
}

BGFX_C_API int32_t bgfx_net_host_buffer_refs(void* _header)
{
	return ( (bgfx_net_host_buffer_t*)_header)->refs.load();
}

BGFX_C_API void bgfx_net_host_buffer_release(void* _header)
{
	bgfx_net_host_buffer_t* header = (bgfx_net_host_buffer_t*)_header;
	if (1 == header->refs.fetch_sub(1) )
	{
		header->~bgfx_net_host_buffer_t();
		free(header);
	}
}

static void hostBufferReleaseFn(void*, void* _userData)
{
	bgfx_net_host_buffer_release(_userData);
}

BGFX_C_API void* bgfx_net_host_buffer_release_fn()
{
	return (void*)hostBufferReleaseFn;
}

BGFX_C_API uint32_t bgfx_net_color_palette_size()
{
	return BGFX_CONFIG_MAX_COLOR_PALETTE;
}

BGFX_C_API uint32_t bgfx_net_max_frame_buffer_attachments()
{
	return BGFX_CONFIG_MAX_FRAME_BUFFER_ATTACHMENTS;
}

BGFX_C_API void bgfx_net_dbg_text(uint16_t _x, uint16_t _y, uint8_t _attr, const char* _text)
{
	bgfx_dbg_text_printf(_x, _y, _attr, "%s", _text);
}

BGFX_C_API uint32_t bgfx_net_layout(uint32_t* _out, uint32_t _capacity)
{
	const uint32_t values[] = { BGFX_NET_LAYOUT_VALUES };
	const uint32_t count = uint32_t(sizeof(values) / sizeof(values[0]) );
	for (uint32_t ii = 0; ii < count && ii < _capacity; ++ii)
	{
		_out[ii] = values[ii];
	}

	return count;
}
