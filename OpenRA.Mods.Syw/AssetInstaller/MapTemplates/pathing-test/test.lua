-- Pathing over a bridge on kmulti1 (Fighter): 20 Korean Footmen packed at the west end of the middle river bridge
-- (deck about 4 cells wide, from 53,54 to 64,46), the front ones already on the deck, are ordered across to 68,44.
-- The next crossing is the north bridge, 35 cells away. Units that treat the other units as walls when they plan a
-- path see the bridge as closed and set off round by the north bridge, or give up and stand idle when there is no way
-- round. The jmods engine fixes this for the first path, but not for the new path a unit plans after waiting in the
-- queue (Move.PopPath, BlockedByActor.All). SYW's Footmen are slow, so units at the back wait long enough for that:
-- on jmods 9f29d43 this test still fails (2026-11-21). It is kept to check a future engine fix.
-- 1. Every unit reaches the east bank by the deadline: within 6 cells of the target and off the deck (y 47 or less;
--    a crowd that fills the target area stops short of it, so "within 3 cells" was too strict for 20 units).
-- 2. No unit strays more than MaxStray cells from the bridge (a detour by the north bridge goes 35 or more).
-- Both numbers are printed, so a run also measures the crossing.
local Target = CPos.New(68, 44)
local BridgeCentre = CPos.New(59, 50)
local Deadline = 1500
local MaxStray = 15
local Start = {
    { 54, 52 }, { 55, 52 }, { 52, 53 }, { 53, 53 }, { 54, 53 }, { 55, 53 }, { 56, 53 }, { 52, 54 }, { 53, 54 }, { 54, 54 },
    { 55, 54 }, { 56, 54 }, { 52, 55 }, { 53, 55 }, { 54, 55 }, { 55, 55 }, { 56, 55 }, { 53, 56 }, { 54, 56 }, { 55, 56 }
}

local function Distance(a, b)
    return math.max(math.abs(a.X - b.X), math.abs(a.Y - b.Y))
end

WorldLoaded = function()
    local group = Player.GetPlayer("Group")
    local units = { }
    for _, c in ipairs(Start) do
        units[#units + 1] = Actor.Create("kfootman", true, { Owner = group, Location = CPos.New(c[1], c[2]) })
    end

    Camera.Position = Map.CenterOfCell(BridgeCentre)
    local arrived, farthest = { }, { }
    Later(5, function()
        for _, u in ipairs(units) do u.Move(Target) end
    end)

    local ticks = 5
    local function Sample()
        ticks = ticks + 5
        local all = true
        for i, u in ipairs(units) do
            if not u.IsDead then
                local c = u.Location
                farthest[i] = math.max(farthest[i] or 0, Distance(c, BridgeCentre))
                if not arrived[i] and Distance(c, Target) <= 6 and c.Y <= 47 then arrived[i] = ticks end
            end
            all = all and arrived[i] ~= nil
        end

        if not all and ticks < Deadline then
            Later(5, Sample)
            return
        end

        local count, last, stray = 0, 0, 0
        for i = 1, #units do
            if arrived[i] then
                count = count + 1
                last = math.max(last, arrived[i])
            end
            stray = math.max(stray, farthest[i] or 0)
        end

        Check(count == #units, "the whole group crosses the bridge by tick " .. Deadline .. " (" .. count .. " of " .. #units .. ", the last at tick " .. last .. ")")
        Check(stray <= MaxStray, "no unit takes a detour (the farthest went " .. stray .. " cells from the bridge)")
    end

    Later(10, Sample)
    FinishWhenDone("PATHING", Deadline + 20)
end
