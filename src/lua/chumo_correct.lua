-- 仅从公开词表生成纠错索引。一次只建议一个词，不修改拼音和光标。
local traditional = Opencc("s2t.json")
local exact, missing

local function add(code, text)
    if #code > 33 or exact[code] then return end
    exact[code] = text
    -- 不补末尾未打完的字母，避免影响正常输入的前缀。
    for i = 1, #code - 1 do
        local shorter = code:sub(1, i - 1) .. code:sub(i + 1)
        missing[shorter] = missing[shorter] or text
    end
end

local function index()
    exact, missing = {}, {}
    local common = require("chumo_common")
    for code, text in common:gmatch("([a-z]+)=(%S+)") do add(code, text) end
    local file = io.open(rime_api.get_user_data_dir() .. "/chumo_pinyin.dict.yaml", "rb")
    if not file then return end
    for line in file:lines() do
        local text, syllables = line:match("^([^\t#]+)\t([a-z ]+)\t")
        if text then add(syllables:gsub(" ", ""), text) end
    end
    file:close()
end

local neighbors = {
    q="wa", w="qeas", e="wrsd", r="etdf", t="ryfg", y="tugh", u="yihj",
    i="uojk", o="ipkl", p="ol", a="qwsz", s="awedxz", d="serfcx",
    f="drtgvc", g="ftyhvb", h="gyujbn", j="huiknm", k="jiolm", l="kop",
    z="asx", x="zsdc", c="xdfv", v="cfgb", b="vghn", n="bhjm", m="njk"
}

local function suggest(code)
    if not exact then index() end
    if exact[code] then return end
    -- 四字母的简拼和短词很多，仅为漏键补充候选。
    if #code == 4 then return missing[code] end
    for i = 1, #code - 1 do
        local a, b = code:sub(i, i), code:sub(i + 1, i + 1)
        local left, right = code:sub(1, i - 1), code:sub(i + 2)
        local word = exact[left .. (a == b and a or b .. a) .. right]
        if word then return word end
    end
    if missing[code] then return missing[code] end
    for i = #code, 1, -1 do
        local left, right = code:sub(1, i - 1), code:sub(i + 1)
        for key in neighbors[code:sub(i, i)]:gmatch(".") do
            local word = exact[left .. key .. right]
            if word then return word end
        end
    end
end

local function correction(ctx)
    local code = ctx.input
    if #code < 4 or #code > 32 or not ctx:get_option("chumo_correction")
        or ctx.caret_pos ~= #code or not code:match("^[a-uw-z][a-z]+$") then return end
    local segment = ctx.composition:back()
    if not segment or segment.start ~= 0 or segment._end ~= #code then return end
    local text = suggest(code)
    if text then return ctx:get_option("zh_simp") and text or traditional:convert(text) end
end

return function(input, env)
    local ctx = env.engine.context
    local word = correction(ctx)
    local first = true
    for cand in input:iter() do
        if first and word then
            -- 词库中的整词和个人短语保留首位，优先替换临时拼凑的句子或半截词。
            local keep = #ctx.input == 4 or
                (cand._end == #ctx.input and cand:get_genuine().type ~= "sentence")
            if keep then yield(cand) end
            if word ~= cand.text or not keep then
                yield(Candidate("chumo_correction", 0, #ctx.input, word, "纠错"))
            end
            if not keep and word ~= cand.text then yield(cand) end
            first = false
        elseif cand.text ~= word then
            yield(cand)
        end
    end
end
