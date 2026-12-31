# after joining a city: rooms anew, content anew, checks. BIN = where the map tool is built (tools/overland/build.sh)
W=${W:-.}; CL=${CL:-"$VCO_CLIENT_PATH"}; BIN=${BIN:-./out/overland-tools}
cd $W; export CL DOTNET_PROCESSOR_COUNT=4 PYTHONUTF8=1; mkdir -p $BIN
git checkout --theirs data/game/rooms/trails 2>/dev/null
grep -lr "<<<<<<<" data/trails data/game/overland docs | head
python tools/overland/ledgerfix.py $W
nice -n 15 dotnet build tools/OpenVCO.Trails -o $BIN/trails -nologo -v q -nodeReuse:false 2>&1 | grep -E "error" | sort -u | head -5 # always: an old one knows neither the new rules nor the new data
# in batches: all names at once are too long for a command line on Windows, and nothing at all was made then
ls data/trails/*/*.trail.txt | xargs -n 60 -P 3 sh -c 'nice -n 15 dotnet "$0" make "$@" --client "$CL" --rooms data/game/rooms/trails' $BIN/trails/OpenVCO.Trails.dll > $BIN/allrooms.log 2>&1 || true
want=$(ls data/trails/*/*.trail.txt | wc -l); good=$(grep -c ": good" $BIN/allrooms.log || true); echo "$good of $want rooms good"; [ "$good" = "$want" ] || echo "ROOMS NOT ALL MADE: $BIN/allrooms.log"; grep -E "problems|PROBLEM|line [0-9]" $BIN/allrooms.log | head
nice -n 15 dotnet run --project tools/OpenVCO.ContentGen -c Release -- generate --client "$CL" 2>&1 | tail -n 2; dotnet build-server shutdown >/dev/null 2>&1
git status --short 2>/dev/null | grep -v "data/game/rooms\|data/trails" | head -30
nice -n 15 dotnet $BIN/trails/OpenVCO.Trails.dll check | grep -vE "  look" | cut -c1-160
nice -n 15 dotnet $BIN/trails/OpenVCO.Trails.dll stand . --client "$CL" | grep -v "good$"; echo JOINEND
