local root = path.getabsolute(path.join(_SCRIPT_DIR, ".."))

dofile(path.join(root, "external/bgfx/scripts/genie.lua"))

local shim = path.join(root, "src/Bgfx.Net/Native/bgfx_net_shim.cpp")

project "bgfx"
	files { shim }

	if _OPTIONS["gcc"] == "wasm" then
		files { path.join(root, "src/Bgfx.Net/Native/bgfx_net_browser.c") }
	end

if _OPTIONS["with-shared-lib"] then
	project "bgfx-shared-lib"
		files { shim }
end
