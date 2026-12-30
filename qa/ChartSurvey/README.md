# Crew map

Press **M** to view the crew’s map. As you travel, each 16 m square whose centre comes within 40 m of you becomes visible to the whole team. This works on land and underwater in Story and Free. Arrivals in a descending capsule and players in orbit don’t chart the ground beneath them.

The world save keeps the crew’s discoveries and the shared map upgrade. Joining players receive the same discoveries. Older saves begin charting at the crew’s current positions because they have no travel history.

Run `dotnet run -c Release` here for the offline checks. They exercise the production survey, wire format and save encoding with simulated players, connections and detached save records. The suite covers map boundaries, exploration while moving, paused worlds, invalid senders, late join, incomplete and reordered transfers, upgrades, idle traffic and save isolation. Live multiplayer, rendering and input require separate in-game checks.
