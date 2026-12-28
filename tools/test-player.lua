-- Used by tools\test-player.ps1: runs player.lua without a window, with a made-up mouse and clock, and checks the volume controls.
local results = io.open(mp.get_opt('test-out'), 'w')
local volume_file = mp.get_opt('player-log'):gsub('[^/\\]+$', 'volume.txt')
local mouse, clock, moved, buttons = { x = 600, y = 300, hover = true }, 0, nil, {}      -- clock: seconds the made-up clock is ahead
mp.get_osd_size = function() return 1366, 768 end
mp.get_mouse_pos = function() return mouse.x, mouse.y end
local real_time = mp.get_time
mp.get_time = function() return real_time() + clock end
local observe, bind = mp.observe_property, mp.add_forced_key_binding
mp.observe_property = function(name, kind, fn)
    if name == 'mouse-pos' then moved = fn return end
    return observe(name, kind, fn)
end
mp.add_forced_key_binding = function(key, name, fn, o) buttons[key] = fn; return bind(key, name, fn, o) end

local function check(what, ok, detail) results:write(ok and 'OK    ' or 'ERROR ', what, ': ', tostring(detail), '\n') end
local function volume() return mp.get_property_number('volume') end
local function saved() local f = io.open(volume_file, 'r'); local v = f and f:read('*l'); if f then f:close() end return tonumber(v) end
local function move(x, y) mouse.x, mouse.y = x, y; moved('mouse-pos', mouse) end
local function leave() moved('mouse-pos', { x = mouse.x, y = mouse.y, hover = false }) end      -- the finger left the screen
local function tap(x, y) mouse.hover = true; move(x, y); buttons.MBTN_LEFT({ event = 'down' }); buttons.MBTN_LEFT({ event = 'up' }); leave() end
local function down() buttons.MBTN_LEFT({ event = 'down' }) end
local function up() buttons.MBTN_LEFT({ event = 'up' }) end
local speaker, slider_middle, slider_bottom, video = { 1321, 723 }, { 1321, 568 }, { 1321, 660 }, { 600, 300 }

-- each step runs after mpv passed on the change of the volume from the step before
local steps = {
    function() moved('mouse-pos', mouse); move(unpack(video)); clock = clock + 1; move(unpack(speaker)) end,
    function() check('the mouse over the speaker changes nothing', volume() == 70, volume()); clock = clock + 1; down(); up() end,
    function() check('a click on the speaker: silent', volume() == 0, volume()); check('the next video will not start silent', saved() == 70, saved()); clock = clock + 1; down(); up() end,
    function() check('another click: the volume before', volume() == 70, volume()); clock = clock + 1; buttons.m() end,
    function() check('M: silent', volume() == 0, volume()); clock = clock + 1; down(); up() end,
    function() check('a click after M: the volume before', volume() == 70, volume()); clock = clock + 1; move(unpack(slider_middle)); down(); up() end,
    function() check('the slider sets the volume', volume() == 50, volume()); check('the volume is remembered', saved() == 50, saved()); clock = clock + 1; down(); move(1321, 600) end,
    function() move(1321, 655) end,
    function() move(unpack(slider_bottom)); up() end,
    function() check('dragged to silence', volume() == 0, volume()); clock = clock + 1; move(unpack(speaker)); clock = clock + 1; down(); up() end,
    function() check('a click after dragging to silence: the volume before dragging', volume() == 50, volume()); for _ = 1, 8 do buttons.WHEEL_DOWN() end end,
    function() check('quiet by the wheel', volume() == 10, volume()); clock = clock + 1; down(); up() end,
    function() check('silent from a quiet volume', volume() == 0, volume()); clock = clock + 1; down(); up() end,
    function() check('back to the quiet volume exactly', volume() == 10, volume()); clock = clock + 1; down(); up() end,
    function() clock = clock + 1; buttons.WHEEL_UP() end,
    function() check('the wheel in silence: louder from 0', volume() == 5, volume()); clock = clock + 10; down(); up() end,
    function() check('a click while the controls are hidden only shows them', volume() == 5, volume()); move(unpack(video)); clock = clock + 5; tap(unpack(speaker)) end,
    function() check('the first touch of a finger only shows the slider', volume() == 5, volume()); clock = clock + 1; tap(unpack(slider_middle)) end,
    function() check('a touch of the slider sets the volume', volume() == 50, volume()); clock = clock + 1; tap(unpack(speaker)) end,
    function() check('the next touch of the speaker: silent', volume() == 0, volume()); clock = clock + 1; tap(unpack(speaker)) end,
    function() check('and back', volume() == 50, volume()); clock = clock + 10; tap(unpack(speaker)) end,
    function() check('a touch after a while only shows the slider again', volume() == 50, volume()); clock = clock + 1; tap(unpack(speaker)) end,
    function() check('silent by a finger', volume() == 0, volume()); clock = clock + 1; mouse.hover = true; move(unpack(video)); down(); up() end,
    function() check('a click into the video pauses, the volume stays', mp.get_property_bool('pause') and volume() == 0, volume()) end,
}
mp.register_event('playback-restart', function()
    if not steps then return end
    local list, i = steps, 0; steps = nil
    local function step()
        i = i + 1
        if not list[i] then results:write('END\n'); results:close(); mp.command('quit') return end
        local ok, e = pcall(list[i]); if not ok then check('step ' .. i, false, e) end
        mp.add_timeout(0.08, step)
    end
    mp.add_timeout(0.3, step)
end)
dofile(mp.get_opt('test-player'))
