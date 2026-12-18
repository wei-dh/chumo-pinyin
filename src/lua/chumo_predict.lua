-- 只有汉字上屏才启动联想。用零长度候选段，不向应用插入触发字符。
local predict = require("chumo_model")
local phrases = require("chumo_phrases")
local processor = {}
local option = "chumo_prediction"
local tag = "chumo_next"
local panel = "chumo_panel"
local gear = "chumo_gear"
local switches = {option, "zh_simp", "ascii_punct", "full_shape"}

local function marked(ctx, name)
    local segment = ctx.composition:back()
    return segment and segment:has_tag(name)
end

local function enabled(ctx)
    return ctx:get_option(option) and not ctx:get_option("ascii_mode")
end

local function menu(ctx, name)
    local segment = Segment(0, 0)
    segment.tags = Set({"placeholder", name})
    ctx.composition:push_back(segment)
    ctx.caret_pos = 0
end

-- 操作项的正文为空，界面只绘制注释。仅在完整的首段插入，
-- 避免在逐段选词或移动光标后点击齿轮时把未完成的文字送入应用。
local function toolbar(input, env)
    local ctx = env.engine.context
    local seg = ctx.composition:back()
    if seg and seg:has_tag(panel) then
        -- 在 uniquifier 之后才展开，避免空正文的操作被去重。
        local labels = {ctx:get_option(option) and "关闭联想" or "开启联想",
            ctx:get_option("zh_simp") and "转繁体" or "转简体",
            ctx:get_option("ascii_punct") and "中文标点" or "英文标点",
            ctx:get_option("full_shape") and "半角" or "全角", "返回"}
        for _, label in ipairs(labels) do yield(Candidate(panel, 0, 0, "", label)) end
        return
    end
    local length = #ctx.input
    local active = env.engine.schema.config:get_int("menu/page_size") == 6
        and seg and seg.start == 0 and seg._end == length and ctx.caret_pos == length
    -- 简繁转换后，基础词和扩展词可能相同。跨页去重后再计数，
    -- 保留文字相同但消耗拼音长度不同的分段选择。
    local n, seen = 0, {}
    local function emit(cand)
        local id = cand.text .. ":" .. cand._end
        if not seen[id] then
            seen[id] = true
            yield(cand)
            n = n + 1
            if active and n % 5 == 0 then
                yield(Candidate(gear, 0, length, "", "⚙"))
            end
        end
    end
    -- 学过的整词按完整拼音匹配，优先保留私人短语和原生首选的分词信息。
    local personal = ""
    if seg and seg.start == 0 and seg._end == length and length > 0
        and ctx.caret_pos == length and ctx:get_option("zh_simp") then
        personal = ctx:get_property("chumo_freq/" .. ctx.input:gsub("'", ""))
    end
    for cand in input:iter() do
        if personal ~= "" then
            local kind = cand:get_genuine().type
            if kind == "table" or kind == "user_table" then emit(cand) end
            for word in personal:gmatch("%S+") do
                if word == cand.text and cand._end == length then
                    emit(cand)
                else
                    local learned = Candidate("chumo_learned", 0, length, word, "")
                    if cand._end == length then learned.preedit = cand.preedit end
                    emit(learned)
                end
            end
            personal = ""
        end
        emit(cand)
    end
end

local function remember(ctx, env)
    env.saved = {code = ctx.input, words = marked(ctx, tag) and ctx:get_property(tag),
                 prefix = env.prefix}
end

local function resume(ctx, env)
    local saved = env.saved
    env.saved = nil
    if not saved then return end
    if saved.code ~= "" then
        ctx.input = saved.code
    elseif saved.words and enabled(ctx) then
        env.prefix = saved.prefix
        ctx:set_property(tag, saved.words)
        menu(ctx, tag)
    end
end

function processor.init(env)
    local ctx = env.engine.context
    env.commit = ctx.commit_notifier:connect(function(c)
        env.pending = nil
        local candidate = c:get_selected_candidate()
        if candidate and candidate.type == gear then
            remember(c, env)
            env.action = gear
            return
        elseif candidate and candidate.type == panel then
            env.action = c.composition:back().selected_index + 1
            return
        end
        local kind = candidate and candidate:get_genuine().type or ""
        local text = c:get_commit_text()
        -- 整词上屏也能学习接续，例如反复输入“项目周报”后从“项目”推荐“周报”。
        if kind ~= "prediction" and #text <= 24 then
            for i = utf8.len(text) - 1, 2, -1 do
                local stem = text:sub(1, utf8.offset(text, i + 1) - 1)
                if phrases[stem] then kind = kind .. "/" .. stem; break end
            end
        end
        c:set_property("chumo_source", kind)
        if not enabled(c) or not candidate or candidate.type == "chumo" then return end
        local previous = marked(c, tag) and env.prefix or ""
        local words, prefix = predict(text, previous, env.engine.schema.config,
            c:get_option("zh_simp"), c:get_property("chumo_freq/" .. text))
        if words then
            env.prefix = prefix
            env.pending = table.concat(words, "\t")
        end
    end)

    -- Commit 回调结束后 Rime 会清空原拼音。在随后的空状态更新里创建菜单。
    env.update = ctx.update_notifier:connect(function(c)
        if c:is_composing() then return end
        local action = env.action
        env.action = nil
        if action then
            if action == gear then
                menu(c, panel)
            else
                local key = switches[action]
                if key then c:set_option(key, not c:get_option(key)) end
                resume(c, env)
            end
            return
        end
        env.saved = nil
        local words = env.pending
        env.pending = nil
        if not words or not enabled(c) then
            env.prefix = nil
            return
        end
        c:set_property(tag, words)
        menu(c, tag)
    end)

    env.option = ctx.option_update_notifier:connect(function(c)
        if not enabled(c) and marked(c, tag) then c:clear() end
    end)
end

function processor.fini(env)
    env.commit:disconnect()
    env.update:disconnect()
    env.option:disconnect()
end

function processor.func(key, env)
    local ctx = env.engine.context
    if key:release() then return 2 end
    local k = key:repr()
    if marked(ctx, panel) then
        if k:match("^[1-5]$") then return 2 end
        if k == "Escape" or k == "BackSpace" or k == "Control+comma" then
            env.action = 5
            ctx:clear()
            return 1
        end
        if k == "space" or k == "Left" or k == "Right" then return 2 end
        ctx:clear()
        return 2
    end
    if k == "Control+comma" and ctx:is_composing() and not ctx:get_option("ascii_mode") then
        remember(ctx, env)
        env.action = gear
        ctx:clear()
        return 1
    end
    if not marked(ctx, tag) then return 2 end
    -- 只把有效的选词键交给原生选择器。其他按键先收起菜单，再正常处理。
    -- Rime 会把 - / = 再派发为翻页键，Page_Down 也可能名为 Next。
    if k == "space" or k == "minus" or k == "equal"
        or key.keycode == 0xff55 or key.keycode == 0xff56 then return 2 end
    if k:match("^[1-5]$") then
        local seg = ctx.composition:back()
        local size = env.engine.schema.config:get_int("menu/page_size")
        local start = seg.selected_index // size * size
        if seg:get_candidate_at(start + tonumber(k) - 1) then return 2 end
    end
    ctx:clear()
    if k == "Escape" or k == "BackSpace" then return 1 end
    return 2
end

local function translate(_, segment, env)
    local ctx = env.engine.context
    if segment:has_tag(panel) then
        yield(Candidate(panel, 0, 0, "", ""))
        return
    end
    if not segment:has_tag(tag) then return end
    for text in ctx:get_property(tag):gmatch("[^\t]+") do
        yield(Candidate("prediction", 0, 0, text, ""))
    end
end

return { processor = processor, translator = translate, toolbar = toolbar }
