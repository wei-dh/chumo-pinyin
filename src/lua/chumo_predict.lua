-- 只有汉字上屏才启动联想。用零长度候选段，不向应用插入触发字符。
local predict = require("chumo_model")
local processor = {}
local option = "chumo_prediction"
local tag = "chumo_next"

local function showing(ctx)
    local segment = ctx.composition:back()
    return segment and segment:has_tag(tag)
end

local function enabled(ctx)
    return ctx:get_option(option) and not ctx:get_option("ascii_mode")
end

function processor.init(env)
    local ctx = env.engine.context
    env.commit = ctx.commit_notifier:connect(function(c)
        env.pending = nil
        if not enabled(c) then return end
        local candidate = c:get_selected_candidate()
        if not candidate or candidate.type == "chumo" then return end
        local previous = showing(c) and env.prefix or ""
        local words, prefix = predict(c:get_commit_text(), previous,
            env.engine.schema.config, c:get_option("zh_simp"))
        if words then
            env.prefix = prefix
            env.pending = table.concat(words, "\t")
        end
    end)

    -- Commit 回调结束后 Rime 会清空原拼音。在随后的空状态更新里创建菜单。
    env.update = ctx.update_notifier:connect(function(c)
        if c:is_composing() then return end
        local words = env.pending
        env.pending = nil
        if not words or not enabled(c) then
            env.prefix = nil
            return
        end
        c:set_property(tag, words)
        local segment = Segment(0, 0)
        segment.tags = Set({"placeholder", tag})
        c.composition:push_back(segment)
        c.caret_pos = 0  -- 通知引擎为这个空段生成候选。
    end)

    env.option = ctx.option_update_notifier:connect(function(c)
        if not enabled(c) and showing(c) then c:clear() end
    end)
end

function processor.fini(env)
    env.commit:disconnect()
    env.update:disconnect()
    env.option:disconnect()
end

function processor.func(key, env)
    local ctx = env.engine.context
    if key:release() or not showing(ctx) then return 2 end
    local k = key:repr()
    -- 只把有效的选词键交给原生选择器。其他按键先收起菜单，再正常处理。
    if k == "space" then return 2 end
    if k:match("^[1-5]$") and ctx.composition:back():get_candidate_at(tonumber(k) - 1) then
        return 2
    end
    ctx:clear()
    if k == "Escape" or k == "BackSpace" then return 1 end
    return 2
end

local function translate(_, segment, env)
    if not segment:has_tag(tag) then return end
    local comment = " 〔联想〕"
    for text in env.engine.context:get_property(tag):gmatch("[^\t]+") do
        yield(Candidate("prediction", 0, 0, text, comment))
        comment = ""
    end
end

return { processor = processor, translator = translate }
