-- GTA VI 1.0.2.1 / VISE. Publie le trajet du repère personnel (slot 0).
-- Références de l'ABI des points : ragetools/vi-natives et Alexr03/x3GPS.
local native = vise.native
local call = native.call
local routeSlot = 0
local indexBuffer = buffer.create(8)
local pointBuffer = buffer.create(32)
local streetBuffer = buffer.create(8)
local crossingBuffer = buffer.create(8)
local textBuffer = buffer.create(256)
local nodeHeading = buffer.create(8)
local nodeLanes = buffer.create(8)
local nodeType = buffer.create(8)
local elapsed = 0
local previousError
local wasActive = false
local session = tostring(vise.time.now()) .. ":" .. tostring(vise.time.clock())
local sequence = 0
local lastRouteLength = 0
local lastDestination
local routeRevision = 0
local hadRoute = false
local arrivalUntil = 0
local lastTurn
local turnNumber = 0

local function distance(a, b)
    return math.sqrt((a.x - b.x)^2 + (a.y - b.y)^2)
end

local function vector(x, y, z)
    if type(x) == "table" then
        x, y, z = x.x, x.y, x.z
    end
    if x == nil or y == nil or z == nil or x ~= x or y ~= y or z ~= z then
        return nil
    end
    if math.abs(x) > 50000 or math.abs(y) > 50000 or math.abs(z) > 5000 then
        return nil
    end
    return {x = x, y = y, z = z}
end

local function routePoint(index)
    buffer.writei32(indexBuffer, 0, index)
    if not call("PATH::_GET_POINT_OF_ROUTE_IN_GPS_SLOT", "i32,buf,buf->b", routeSlot, indexBuffer, pointBuffer) then
        return nil
    end
    return vector(buffer.readf32(pointBuffer, 0), buffer.readf32(pointBuffer, 4), buffer.readf32(pointBuffer, 8))
end

local function streetName(point)
    buffer.fill(streetBuffer, 0, 0)
    local ok = pcall(call, "PATH::GET_STREET_NAME_AT_COORD", "v3,buf,buf->",
        point.x, point.y, point.z, streetBuffer, crossingBuffer)
    if not ok then
        return ""
    end
    local hash = buffer.readu32(streetBuffer, 0)
    if hash == 0 then
        return ""
    end
    local got, length = pcall(call, "VISE::_GET_TEXT_LABEL", "u32,buf,i32->i32", hash, textBuffer, buffer.len(textBuffer))
    if not got or length < 1 or length >= buffer.len(textBuffer) then
        return ""
    end
    return buffer.readstring(textBuffer, 0, length)
end

local function readRoute(count, player, destination)
    local first = routePoint(0)
    local last = routePoint(count - 1)
    if first == nil or last == nil then
        return {}
    end
    local backwards = distance(first, destination) + distance(last, player)
        < distance(last, destination) + distance(first, player)
    local points = {}
    local travelled = 0
    for step = 0, math.min(count - 1, 200) do
        local index = if backwards then count - 1 - step else step
        local point = routePoint(index)
        if point == nil then
            break
        end
        if #points == 0 then
            point.at = 0
            points[1] = point
        else
            local length = distance(points[#points], point)
            if length > 0.6 then
                travelled += length
                point.at = travelled
                points[#points + 1] = point
            end
        end
        if travelled >= 2200 then
            break
        end
    end
    return points
end

local function project(points, player)
    local nearest, progress, gapToRoute = math.huge, 0, math.huge
    -- Évite de sauter sur la partie future d'une route qui passe à proximité.
    for index = 2, math.min(#points, 28) do
        local a, b = points[index - 1], points[index]
        local dx, dy = b.x - a.x, b.y - a.y
        local t = math.clamp(((player.x - a.x)*dx + (player.y - a.y)*dy)/(dx*dx + dy*dy), 0, 1)
        local horizontal = distance(player, {x = a.x + t*dx, y = a.y + t*dy})
        local vertical = player.z - (a.z + t*(b.z - a.z))
        local gap = math.sqrt(horizontal^2 + vertical^2)
        if gap + (b.at / 200) < nearest then
            nearest = gap + (b.at / 200)
            progress = a.at + t*(b.at - a.at)
            gapToRoute = gap
        end
        if b.at > 220 then
            break
        end
    end
    return progress, gapToRoute
end

local function angleAt(points, i, reach)
    local point = points[i]
    local before, after = i - 1, i + 1
    while before > 1 and point.at - points[before].at < reach do
        before -= 1
    end
    while after < #points and points[after].at - point.at < reach do
        after += 1
    end
    local ax, ay = point.x - points[before].x, point.y - points[before].y
    local bx, by = points[after].x - point.x, points[after].y - point.y
    return math.deg(math.atan2(ax*by - ay*bx, ax*bx + ay*by)), points[after]
end

local function nextTurn(points, progress)
    for i = 2, #points - 1 do
        local point = points[i]
        if point.at < progress + 5 then
            continue
        end
        local angle, after = angleAt(points, i, 16)
        local localAngle = angleAt(points, i, 5)
        if math.abs(angle) >= 42 and math.abs(localAngle) >= 23 then
            local direction = if math.abs(angle) > 145 then "uturn" elseif angle > 0 then "left" else "right"
            return point, direction, after
        end
    end
    return nil, nil, nil
end

local function roadClass(point)
    local node = call("PATH::GET_NTH_CLOSEST_VEHICLE_NODE_ID_WITH_HEADING", "v3,i32,buf,buf,i32,f32,b->i32",
        point.x, point.y, point.z, 1, nodeHeading, nodeLanes, 1, 3.0, false)
    if node <= 0 or not call("PATH::_GET_VEHICLE_NODE_TYPE", "i32,buf->b", node, nodeType) then
        return nil
    end
    local kind = buffer.readi32(nodeType, 0)
    local limit = call("PATH::_GET_ROAD_NODE_SPEED_LIMIT", "i32,b->f32", node, false)
    if limit <= 0 then return nil end
    return (kind == 0 and limit >= 22) or (kind == 1 and limit >= 24)
end

local function nextExit(points, progress, maxDistance)
    local lastSample, fastSince, firstSlow, lastFast, candidateFast
    for i, point in ipairs(points) do
        if point.at < progress - 35 then continue end
        if point.at > progress + math.min(650, maxDistance + 100) then break end
        if lastSample and point.at - lastSample < 15 then continue end
        lastSample = point.at
        local fast = roadClass(point)
        if fast == nil then
            fastSince, firstSlow, lastFast = nil, nil, nil
        elseif fast then
            fastSince = fastSince or point.at
            lastFast, firstSlow = i, nil
        elseif fastSince and points[lastFast].at - fastSince >= 24 then
            if not firstSlow then
                firstSlow, candidateFast = i, lastFast
            elseif point.at - points[firstSlow].at >= 18 then
                local bestIndex, bestAngle = nil, 0
                for j = math.max(2, candidateFast - 2), math.min(i, #points - 1) do
                    if points[j].at >= progress + 5 then
                        local angle = angleAt(points, j, 32)
                        if math.abs(angle) > math.abs(bestAngle) then
                            bestIndex, bestAngle = j, angle
                        end
                    end
                end
                -- Une intersection à angle droit est annoncée comme un virage, même en quittant un axe rapide.
                if bestIndex and math.abs(bestAngle) >= 18 and math.abs(bestAngle) <= 65 then
                    return points[bestIndex], if bestAngle > 0 then "exitLeft" else "exitRight", point
                end
                fastSince, firstSlow, lastFast = nil, nil, nil
            end
        else
            fastSince, firstSlow, lastFast = nil, nil, nil
        end
    end
    return nil, nil, nil
end

local function publish(fields)
    sequence += 1
    fields.session = session
    fields.sequence = sequence
    vise.storage.set("navigation", fields)
end

local function inactive()
    if wasActive then
        publish({active = false})
    end
    wasActive = false
end

local function update()
    if not native.available() then
        return
    end
    if call("DLC::GET_IS_LOADING_SCREEN_ACTIVE", "->b") then
        inactive()
        lastDestination, hadRoute = nil, false
        arrivalUntil = 0
        return
    end
    local ped = call("PLAYER::PLAYER_PED_ID", "->h")
    if not native.handle_valid(ped) or not call("PED::IS_PED_IN_ANY_VEHICLE", "h,b->b", ped, false) then
        inactive()
        return
    end

    local player = vector(call("ENTITY::GET_ENTITY_COORDS", "h,b->v3", ped, false))
    if not player then
        inactive()
        return
    end
    local now = vise.time.clock()
    if not call("MAP::IS_WAYPOINT_ACTIVE", "->b") then
        if hadRoute and lastDestination and distance(player, lastDestination) < 30 then
            arrivalUntil = now + 5
        end
        lastDestination, hadRoute = nil, false
        if now < arrivalUntil then
            wasActive = true
            publish({active = true, kind = "arrive", route = routeRevision, meters = 0})
        else
            inactive()
        end
        return
    end
    local destination = vector(call("MAP::_GET_WAYPOINT_COORDS", "->v3"))
    if not destination then
        inactive()
        return
    end

    local newDestination = lastDestination == nil or distance(lastDestination, destination) > 12
    if newDestination then
        routeRevision += 1
        lastDestination = destination
        hadRoute = false
        arrivalUntil = 0
        lastTurn = nil
    end

    local direct = distance(player, destination)
    local length = call("PATH::_GET_ROUTE_LENGTH_IN_GPS_SLOT", "i32->f32", routeSlot)
    local count = call("PATH::_GET_POINTS_COUNT_OF_ROUTE_IN_GPS_SLOT", "i32->i32", routeSlot)
    if direct < 22 and (count < 2 or length < 45) then
        wasActive = true
        publish({active = true, kind = "arrive", route = routeRevision, meters = 0})
        return
    end
    if count < 2 or count > 12000 or length <= 0
        or call("PATH::_IS_PENDING_ROUTE_IN_GPS_SLOT", "i32->b", routeSlot) then
        inactive()
        return
    end

    local points = readRoute(count, player, destination)
    if #points < 2 then
        inactive()
        return
    end
    if hadRoute and length > lastRouteLength + 160 then
        routeRevision += 1
        lastTurn = nil
    end
    lastRouteLength, hadRoute, wasActive = length, true, true

    local progress, gap = project(points, player)
    local speed = call("ENTITY::GET_ENTITY_SPEED", "h->f32", ped)
    if gap > 38 then
        lastTurn = nil
        publish({active = true, kind = "rejoin", route = routeRevision, meters = math.floor(gap + 0.5), speed = speed})
        return
    end
    local turn, kind, after = nextTurn(points, progress)
    local exit, exitKind, exitAfter = nextExit(points, progress, if turn then turn.at - progress else math.huge)
    if exit and (not turn or exit.at <= turn.at + 40) then
        turn, kind, after = exit, exitKind, exitAfter
    end
    local known = turn ~= nil or distance(points[#points], destination) < 40
    local meters = math.max(0, (if turn then turn.at else points[#points].at) - progress)
    local seconds = math.max(1, math.floor(meters / math.clamp(speed, 8, 40) + 0.5))
    local road = streetName(player)
    local nextRoad = if after then streetName(after) else ""
    local group = "straight"
    if turn then
        local sameSide = lastTurn and (lastTurn.kind == kind
            or (lastTurn.kind == "exitLeft" and kind == "left") or (lastTurn.kind == "exitRight" and kind == "right"))
        if not sameSide or distance(lastTurn.point, turn) > 35
            or (lastTurn.meters < 16 and meters > lastTurn.meters + 22) then
            turnNumber += 1
            lastTurn = {point = turn, kind = kind, meters = meters}
        else
            kind = lastTurn.kind
            lastTurn.meters = meters
        end
        group = tostring(turnNumber)
    end
    publish({
        active = true,
        kind = kind or "straight",
        route = routeRevision,
        turn = group,
        road = road,
        nextRoad = nextRoad,
        meters = math.floor(meters + 0.5),
        seconds = seconds,
        speed = speed,
        known = known,
    })
end

-- GTA VI 1.0.2.1: flag 0x4000000 follows the waypoint route.
-- Clear only the active driving task on the player's own character.
local pilot, pilotCommand, commandId = nil, nil, 0
local pilotStatus, pilotReason, pilotRefresh = nil, "", 0
local takeoverKeys = {"W", "A", "S", "D", "Z", "Q", "SPACE", "UP", "DOWN", "LEFT", "RIGHT"}
local drivingControls = {0x5B9FD4E2, 0x6E1F639B, 0x65D24C98, 0xF1E2852C}

local function stopPilot(reason)
    if pilot and native.available() and native.handle_valid(pilot.ped) then
        call("TASK::CLEAR_PED_TASKS", "h,b,b,b->", pilot.ped, false, false, false)
    end
    pilot, pilotReason = nil, reason
end

local function manualInput()
    for _, key in ipairs(takeoverKeys) do
        if vise.input.is_down(key) or vise.input.just_pressed(key) then return true end
    end
    for _, action in ipairs(drivingControls) do
        if math.abs(call("PAD::GET_CONTROL_NORMAL", "i32,u32->f32", 0, action)) > 0.26 then
            return true
        end
    end
    return math.abs(vise.input.pad_axis("LX")) > 0.26
        or vise.input.pad_axis("LT") > 0.24 or vise.input.pad_axis("RT") > 0.24
end

local function driveStyle(settings)
    -- Keep pedestrian avoidance. The traffic toggle adds following/avoidance flags.
    local style = if settings.rules then 786594 else 786466
    if settings.traffic then style = bit32.bor(style, 0x1, 0x8) end
    return bit32.bor(style, 0x4000000)
end

local function cruiseSpeed(settings, position, remaining)
    local cap = settings.limit / 3.6
    if settings.rules then
        local node = call("PATH::GET_NTH_CLOSEST_VEHICLE_NODE_ID_WITH_HEADING", "v3,i32,buf,buf,i32,f32,b->i32",
            position.x, position.y, position.z, 1, nodeHeading, nodeLanes, 1, 3.0, false)
        if node > 0 then
            local limit = call("PATH::_GET_ROAD_NODE_SPEED_LIMIT", "i32,b->f32", node, false)
            if limit > 0 then cap = math.min(cap, limit) end
        end
    end
    if remaining < 65 then
        cap = math.min(cap, math.clamp((remaining - 10) / 3, 3, 11))
    end
    return cap
end

vise.events.on("ducratif.gps.pilot", function(command)
    if type(command) == "table" and command.session == session and type(command.id) == "number"
        and command.id > commandId and (not pilotCommand or command.id > pilotCommand.id) then
        pilotCommand = command
    end
end)

local function updatePilot()
    local available = native.available() and not call("DLC::GET_IS_LOADING_SCREEN_ACTIVE", "->b")
    local ped = if available then call("PLAYER::PLAYER_PED_ID", "->h") else nil
    local vehicle, position, destination, remaining
    local ready, reason = false, "vehicle"
    if ped and native.handle_valid(ped) and call("PED::IS_PED_IN_ANY_VEHICLE", "h,b->b", ped, false) then
        local candidate = call("PED::GET_VEHICLE_PED_IS_USING", "h->h", ped)
        if native.handle_valid(candidate)
            and call("VEHICLE::GET_PED_IN_VEHICLE_SEAT", "h,i32,b->h", candidate, -1, false) == ped
            and call("VEHICLE::IS_VEHICLE_DRIVEABLE", "h,b,b,b->b", candidate, false, false, false) then
            local model = call("ENTITY::GET_ENTITY_MODEL", "h->u64", candidate)
            if call("VEHICLE::IS_THIS_MODEL_A_CAR", "u64->b", model)
                or call("VEHICLE::IS_THIS_MODEL_A_BIKE", "u64->b", model) then
                vehicle = candidate
                reason = "waypoint"
            end
        end
    end
    if vehicle then
        position = vector(call("ENTITY::GET_ENTITY_COORDS", "h,b->v3", ped, false))
        if position and call("MAP::IS_WAYPOINT_ACTIVE", "->b") then
            destination = vector(call("MAP::_GET_WAYPOINT_COORDS", "->v3"))
            remaining = call("PATH::_GET_ROUTE_LENGTH_IN_GPS_SLOT", "i32->f32", routeSlot)
            ready = destination ~= nil and remaining > 18
                and call("PATH::_GET_POINTS_COUNT_OF_ROUTE_IN_GPS_SLOT", "i32->i32", routeSlot) >= 2
                and not call("PATH::_IS_PENDING_ROUTE_IN_GPS_SLOT", "i32->b", routeSlot)
            reason = if ready then "ready" else "route"
        end
    end

    local now = vise.time.clock()
    if pilot then
        if not vehicle or pilot.vehicle ~= vehicle or pilot.ped ~= ped then
            stopPilot("vehicle")
        elseif position and distance(position, pilot.target) < 28 and (not destination or remaining < 20) then
            call("VEHICLE::BRING_VEHICLE_TO_HALT", "h,f32,i32,b,b,b->", vehicle, 7, 500, false, false, false)
            stopPilot("arrived")
            if destination and distance(destination, position) < 28 then
                call("MAP::SET_WAYPOINT_OFF", "->")
                ready = false
            end
        elseif not destination then
            stopPilot("removed")
        elseif distance(destination, pilot.target) > 10 then
            stopPilot("changed")
        end
    end
    if pilotCommand then
        local command = pilotCommand
        pilotCommand, commandId = nil, command.id
        if command.action == "stop" then
            stopPilot("stopped")
        elseif command.action == "start" and not pilot and not ready then
            pilotReason = reason
        elseif type(command.limit) == "number" and command.limit == command.limit then
            local settings = {limit = math.clamp(command.limit, 20, 160), traffic = command.traffic == true, rules = command.rules == true}
            local style = driveStyle(settings)
            if command.action == "start" and not pilot then
                local cap = cruiseSpeed(settings, position, remaining)
                call("TASK::TASK_VEHICLE_DRIVE_WANDER", "h,h,f32,u32,b,b,b->", ped, vehicle, cap, style, false, false, false)
                pilot = {
                    ped = ped, vehicle = vehicle, target = destination, settings = settings, cap = cap,
                    started = now, nextCap = now + 0.65, lastProgress = now, remaining = remaining,
                }
                pilotReason = ""
            elseif command.action == "settings" and pilot then
                if pilot.fallback then style = bit32.band(style, bit32.bnot(0x4000000)) end
                call("TASK::SET_DRIVE_TASK_DRIVING_STYLE", "h,u32,b->", ped, style, false)
                pilot.settings, pilot.nextCap = settings, 0
            end
        end
    end
    if pilot and now >= pilot.nextCap then
        if remaining and remaining > 0 and position then
            local cap = cruiseSpeed(pilot.settings, position, remaining)
            if remaining < pilot.remaining - 12 then
                pilot.lastProgress, pilot.remaining = now, remaining
            end
            if now - pilot.lastProgress > 55 then
                if pilot.fallback then
                    stopPilot("blocked")
                else
                    local node = buffer.create(16)
                    local target = pilot.target
                    if call("PATH::GET_CLOSEST_VEHICLE_NODE_WITH_HEADING", "v3,buf,buf,i32,f32,b->b",
                        target.x, target.y, target.z, node, nodeHeading, 1, 3.0, false) then
                        target = vector(buffer.readf32(node, 0), buffer.readf32(node, 4), buffer.readf32(node, 8)) or target
                    end
                    local style = bit32.band(driveStyle(pilot.settings), bit32.bnot(0x4000000))
                    call("TASK::TASK_VEHICLE_DRIVE_TO_COORD", "h,h,v3,f32,i32,u32,i32,f32,f32->",
                        ped, vehicle, target.x, target.y, target.z, cap, 1, 0, style, 10, -1)
                    pilot.lastProgress, pilot.remaining, pilot.fallback = now, remaining, true
                end
            end
            if pilot and math.abs(cap - pilot.cap) >= 0.15 then
                call("TASK::SET_DRIVE_TASK_CRUISE_SPEED", "h,f32,b->", ped, cap, false)
                pilot.cap = cap
            end
        end
        if pilot then pilot.nextCap = now + 0.65 end
    end
    local state = {
        ready = ready,
        active = pilot ~= nil,
        reason = if pilot then "active" elseif pilotReason ~= "" then pilotReason else reason,
        session = session,
        command = commandId,
        cap = if pilot then math.floor(pilot.cap * 3.6 + 0.5) else 0,
    }
    if not pilotStatus or state.ready ~= pilotStatus.ready or state.active ~= pilotStatus.active
        or state.reason ~= pilotStatus.reason or state.command ~= pilotStatus.command or state.cap ~= pilotStatus.cap
        or now >= pilotRefresh then
        state.beat = now
        vise.storage.set("pilot", state)
        pilotStatus, pilotRefresh = state, now + 0.9
    end
end

publish({active = false})
local pilotElapsed, pilotError = 0, nil
vise.on_tick(function(dt)
    if pilot and vise.time.clock() > pilot.started + 0.65 and manualInput() then
        stopPilot("manual")
        pilotElapsed = 1
    end
    pilotElapsed += dt
    if pilotElapsed < 0.16 then return end
    pilotElapsed = 0
    local ok, err = pcall(updatePilot)
    if not ok and err ~= pilotError then
        pilotError = err
        vise.log("GPS Personnel | pilote : " .. tostring(err))
    end
end)
vise.on_unload(function(reason)
    if reason ~= "shutdown" then stopPilot("stopped") end
end)

vise.on_tick(function(dt)
    elapsed += dt
    if elapsed < 0.75 then
        return
    end
    elapsed = 0
    local ok, err = pcall(update)
    if not ok and err ~= previousError then
        previousError = err
        vise.log("GPS Personnel | " .. tostring(err))
    end
end)
vise.log("GPS Personnel | script chargé")
