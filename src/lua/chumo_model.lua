-- 内置接话优先，缺位时从小狼毫的有序 essay.txt 取高频续词。
-- 词表按需读取，多个输入会话共享只读数据。上下文由各会话分别传入。
local phrases = require("chumo_phrases")
local traditional = Opencc("s2t.json")
local simplified = Opencc("t2s.json")
local essay
local limit = 30

local function han(text)
    if text == "" then return false end
    for _, cp in utf8.codes(text) do
        if cp < 0x3400 or cp > 0x9fff then return false end
    end
    return true
end

-- 在 UTF-8 排序的文本中二分查找首个前缀匹配行。每次比较都从行首开始。
local function first_line(data, prefix)
    local function line_at_or_after(offset)
        if offset <= 1 then return 1 end
        return (data:find("\n", offset - 1, true) or #data) + 1
    end
    local left, right = 1, #data + 1
    while left < right do
        local middle = (left + right) // 2
        local start = line_at_or_after(middle)
        if start <= #data and data:sub(start, start + #prefix - 1) < prefix then
            left = middle + 1
        else
            right = middle
        end
    end
    return line_at_or_after(left)
end

local function by_frequency(stem, offer)
    if essay == nil then
        local file = io.open(rime_api.get_shared_data_dir() .. "/essay.txt", "rb")
        essay = file and file:read("*a") or ""
        if file then file:close() end
    end
    if essay == "" then return end
    local prefix = traditional:convert(stem)
    local pos = first_line(essay, prefix)
    local best = {}
    while essay:sub(pos, pos + #prefix - 1) == prefix do
        local _, last, tail, count = essay:find("^([^\t\r\n]*)\t(%d+)", pos + #prefix)
        if not last then break end
        pos = (essay:find("\n", last, true) or #essay) + 1
        local freq = tonumber(count)
        if freq >= 50 and #tail <= 15 and han(tail) then
            local index = #best + 1
            while index > 1 and freq > best[index - 1].freq do index = index - 1 end
            if index <= limit then
                table.insert(best, index, {text = tail, freq = freq})
                best[limit + 1] = nil
            end
        end
    end
    for _, entry in ipairs(best) do offer(simplified:convert(entry.text)) end
end

-- 句末语气词不单独查词表，避免在“你好吗”之后推荐“吗啡”等无关词。
local particles = { ["吗"]=true, ["呢"]=true, ["吧"]=true, ["啦"]=true,
    ["呀"]=true, ["啊"]=true, ["哦"]=true, ["嘛"]=true, ["哇"]=true }

local function predict(text, previous, config, use_simplified, learned)
    if not han(text) then return end
    local word = simplified:convert(text)
    local context = (previous or "") .. word
    context = context:sub(utf8.offset(context, -6) or 1)
    local words, used = {}, {}
    local function offer(continuation)
        if #words >= limit or continuation == word then return end
        local rendered = use_simplified and continuation or traditional:convert(continuation)
        if not used[rendered] then
            used[rendered] = true
            words[#words + 1] = rendered
        end
    end

    -- 手动指定的顺序优先，其次是用户反复选中的接续词。没有内置搭配时也能联想。
    for item in (config:get_string("chumo_next/" .. context) or ""):gmatch("%S+") do offer(item) end
    for item in (learned or ""):gmatch("%S+") do offer(item) end
    -- 优先匹配最长上下文，例如“我想去”，再回退到“想去”和“去”。
    -- 不把任意长句的最后一个汉字单独当作已经输入的词。
    local shortest = utf8.len(word) == 1 and 1 or 2
    for length = utf8.len(context), shortest, -1 do
        local stem = context:sub(utf8.offset(context, -length))
        if stem ~= context then
            local preferred = config:get_string("chumo_next/" .. stem)
            for item in (preferred or ""):gmatch("%S+") do offer(item) end
        end
        for item in (phrases[stem] or ""):gmatch("%S+") do offer(item) end
        if #words < limit and not particles[stem] then by_frequency(stem, offer) end
        if #words >= limit then break end
    end
    if #words > 0 then return words, context end
end

return predict
