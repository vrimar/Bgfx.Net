local root = path.getabsolute(path.join(_SCRIPT_DIR, ".."))
local scripts = path.join(root, "external/bgfx/scripts")
package.path = scripts .. "/?.lua;" .. package.path

newoption {
	trigger = "out",
	value = "path",
	description = "Where to write the JSON model",
}

local function is_array(t)
	local n = 0
	for k in pairs(t) do
		if type(k) ~= "number" or k < 1 or k % 1 ~= 0 then
			return false
		end
		n = n + 1
	end
	return n == #t
end

local function encode_string(s)
	return '"' .. s:gsub('[%c"\\]', function(c)
		local map = { ['"'] = '\\"', ['\\'] = '\\\\', ['\n'] = '\\n', ['\r'] = '\\r', ['\t'] = '\\t' }
		return map[c] or string.format("\\u%04x", c:byte())
	end) .. '"'
end

local refs = {}

local derived = {
	aname = true, aname_cpp2c = true, alter_cname = true, alter_name = true,
	conversion = true, conversion_back = true, cpptype = true, methods = true,
	multicfunc = true, out_conversion = true, out_conversion_back = true,
	ptype = true, ref = true, ret_conversion = true, ret_conversion_cpp2c = true,
	ret_postfix = true, ret_postfix_cpp2c = true, ret_prefix = true,
	ret_prefix_cpp2c = true, substruct = true, this_conversion = true,
	this_to_c = true, this_type = true, type = true, typename = true,
}

local function duplicates_named(tbl, v)
	if type(v) == "string" then
		return tbl[v] == true
	end
	for k, other in pairs(tbl) do
		if type(k) == "string" and other == v then
			return true
		end
	end
	return false
end

local function encode(value, out, stack, where, problems, top)
	local t = type(value)
	if t == "table" and not top and refs[value] then
		out[#out + 1] = '{"$ref":' .. encode_string(refs[value]) .. '}'
		return
	end
	if t == "string" then
		out[#out + 1] = encode_string(value)
	elseif t == "number" then
		out[#out + 1] = (value % 1 == 0) and string.format("%d", value) or tostring(value)
	elseif t == "boolean" then
		out[#out + 1] = tostring(value)
	elseif t == "nil" then
		out[#out + 1] = "null"
	elseif t == "table" then
		if stack[value] then
			problems[#problems + 1] = "cycle at " .. where
			out[#out + 1] = "null"
			return
		end
		stack[value] = true
		if next(value) ~= nil and is_array(value) then
			out[#out + 1] = "["
			for i, v in ipairs(value) do
				if i > 1 then out[#out + 1] = "," end
				encode(v, out, stack, where .. "[" .. i .. "]", problems, top == "list")
			end
			out[#out + 1] = "]"
		else
			local keys = {}
			for k in pairs(value) do
				if derived[k] then
				elseif type(k) ~= "string" then
					if not duplicates_named(value, value[k]) then
						problems[#problems + 1] = "positional " .. tostring(value[k]) .. " at " .. where
					end
				else
					keys[#keys + 1] = k
				end
			end
			table.sort(keys)
			out[#out + 1] = "{"
			for i, k in ipairs(keys) do
				if i > 1 then out[#out + 1] = "," end
				out[#out + 1] = encode_string(k) .. ":"
				encode(value[k], out, stack, where .. "." .. k, problems)
			end
			out[#out + 1] = "}"
		end
		stack[value] = nil
	else
		problems[#problems + 1] = t .. " at " .. where
		out[#out + 1] = "null"
	end
end

newaction {
	trigger = "idl-dump",
	description = "Dump the bgfx.idl model as JSON",
	execute = function()
		local codegen = require "codegen"
		local idl = codegen.idl(path.join(scripts, "bgfx.idl"))
		local out, problems = {}, {}
		local types, funcs = {}, {}
		for i, v in ipairs(idl.types) do
			types[i] = v
			refs[v] = (v.parent_class and (v.parent_class.name .. "::") or "") .. v.name
		end
		for i, v in ipairs(idl.funcs) do
			if v.vararg and v.args[#v.args].fulltype == "..." then
				v.args[#v.args] = nil
			end
			funcs[i] = v
		end
		out[#out + 1] = string.format('{"version":%d,"types":', idl._version or 0)
		encode(types, out, {}, "$.types", problems, "list")
		out[#out + 1] = ',"funcs":'
		encode(funcs, out, {}, "$.funcs", problems, "list")
		out[#out + 1] = "}"
		local file = assert(io.open(_OPTIONS["out"], "wb"))
		file:write(table.concat(out))
		file:close()
		print(string.format("types=%d funcs=%d problems=%d", #idl.types, #idl.funcs, #problems))
		for i = 1, math.min(#problems, 20) do
			print("  " .. problems[i])
		end
	end,
}
