-- v 开头的完整指令才生成候选。所有时间都取自本机。
local weekdays = { "日", "一", "二", "三", "四", "五", "六" }
local replies = {
    vsd = { "收到，谢谢！", "收到，我看一下。", "好的，稍后回复你。" },
    vxx = { "谢谢！", "谢谢，辛苦了！", "非常感谢你的帮助！" },
}

return function(input, seg)
    if input:sub(1, 1) ~= "v" then return end

    local function offer(text, note)
        local item = Candidate("chumo", seg.start, seg._end, text, " " .. note)
        item.quality = 50
        yield(item)
    end

    if input == "vhelp" then
        offer("vrq", "日期")
        offer("vsj", "时间")
        offer("vxq", "星期")
        offer("vsd", "收到")
        offer("vxx", "感谢")
    elseif replies[input] then
        for _, text in ipairs(replies[input]) do offer(text, "快捷回复") end
    elseif input == "vrq" or input == "vsj" or input == "vxq" then
        local now = os.time()
        local t = os.date("*t", now)
        local day = string.format("%d年%d月%d日", t.year, t.month, t.day)
        local week = "星期" .. weekdays[t.wday]
        if input == "vrq" then
            offer(os.date("%Y-%m-%d", now), "今天")
            offer(day, "中文日期")
            offer(day .. " " .. week, "含星期")
            offer(os.date("%Y%m%d", now), "紧凑日期")
        elseif input == "vsj" then
            offer(os.date("%H:%M", now), "时间")
            offer(os.date("%H:%M:%S", now), "含秒")
            offer(os.date("%Y-%m-%d %H:%M:%S", now), "日期时间")
        else
            offer(week, "今天")
            offer("周" .. weekdays[t.wday], "简写")
        end
    end
end
