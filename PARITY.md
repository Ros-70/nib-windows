# Nib for Windows and Nib v4.6 on Android, line by line

Nib for Windows is finished when every line here is **done**, or the owner has accepted the difference.

**done**: works and is tested as the last column says · **trial**: in the trial, and still to be tried on the laptop · **part**: partly there · **stage N**: planned for that stage · **differs**: Windows does it another way, to be accepted by the owner · **left out**: by the owner's decision

How it is tested: **U** unit tests (`tests/Nib.Tests`) · **A** the real, installed app with a simulated pen, fingers, mouse and keys (`tests/Nib.Drive`) · **L** only on the laptop

## Writing

| Feature | State | Tested |
|---|---|---|
| The line follows the pen at once ("Quick ink", with a switch) | trial | A; the delay itself L |
| Pressure makes the line thicker | trial | U, A, L |
| Ball, fountain, pencil, brush and dashed pen | trial | U, A |
| 8 presets; hold one to save the current pen | trial | A |
| Colours and thickness with a preview | part: the eight colours; the colour wheel is stage 3 | A |
| Highlighter | stage 3 (drawn when in a backup) | U |
| Revision tape | stage 3 (drawn when in a backup; a tap shows and hides it) | U |
| Eraser for whole strokes, or only what it touches; its size | trial | U, A |
| The pen's button erases | trial | A, L |
| Resting eraser: still and light for 0.5 s, erases what the circle touches, undo brings it back | trial | U, A, L |
| Resting eraser: time, lightness, pressure meter, off switch; learns the usual pressure | trial | U, L |
| Undo and redo | trial | U, A |
| The palm leaves no mark | trial | U, L |
| Draw with finger | trial | U |
| Mouse: dragging draws, the wheel scrolls, Ctrl and wheel zooms | trial, new on Windows | U, A |
| Keys: Ctrl+Z, Ctrl+Y, Esc and the like | part | A |
| A rough shape becomes neat when the pen is held still at the end | trial | U, A |

## The page

| Feature | State | Tested |
|---|---|---|
| One finger scrolls, two zoom | trial | U, A |
| A swipe turns the page; the arrows too; a new page after the last | trial | U, A |
| Page flip animation with a switch | stage 3 | |
| Ruled, plain and grid paper, per page | trial | U, A |
| Dotted, 1 mm graph, checklist, Cornell, daily, weekly, timetable, assignments, revision planner | trial | U |
| Save this page as a template; delete a template | stage 3 | |
| Paper size, direction and page colour when making a notebook | stage 2 (shown when in a backup) | U |
| Change the page colour later; colour wheel | stage 3 | |
| Clear page; undo brings it back | trial | U |
| Delete a page | stage 3 | |
| Text panel; Copy text | trial | A |
| Endless page | stage 3 (formats are ready) | U |
| All pages in small: go to, add after, move, delete | stage 3 | |
| Saves by itself, two seconds after writing and on closing | trial | U, A |
| Any window size, portrait and landscape, any display scale | trial | A (100 % and 150 %), L |

## Handwriting to text

| Feature | State | Tested |
|---|---|---|
| By itself, line by line; only changed lines are read again | trial | U, A |
| Reading time is shown | trial | A |
| Numbers: no letters mixed in; spaces between numbers stay | trial | U |
| Arrows are read | trial | U |
| Letters gone over twice; later corrections read in their place | trial | U |
| Typed text and tables are read in their place | trial | U |
| Handwriting engine: Windows' own, offline | differs: Google's engine does not exist for Windows | U, accuracy L |
| First use: a one-time download | differs: only if Windows has no English handwriting; Nib shows the steps | L |

## Speaking

| Feature | State | Tested |
|---|---|---|
| Speech to text on the page and in table cells | left out by the owner, 1 Jan 2027 | |

## Text, shapes, tables

| Feature | State | Tested |
|---|---|---|
| Typed text: add, correct, size, colour, delete | stage 3 (shown when in a backup) | U |
| Shapes: rectangle, ellipse, diamond, triangle, line, arrow | stage 3 (shown when in a backup) | U, A |
| Labels in shapes; arrows attach and follow; shapes line up with the grid | stage 3 | |
| Select with a loop or a tap; move, resize, duplicate, delete | stage 3 | |
| Tables: make, move, resize by handles | stage 3 (shown when in a backup) | U |
| Tables: write in cells with the pen; type; next cell | stage 3 | |
| Tables: convert handwriting to text | stage 3 | |
| Tables: rows and columns, join, cells, style | stage 3 | |
| Tables: sum and average | stage 3 (shown when in a backup) | U |
| Tables: copy and paste with Excel | stage 3 | |
| Ruler, protractor, compass, true to the paper size | stage 3 | |

## Insert, headings, links

| Feature | State | Tested |
|---|---|---|
| Pictures from a folder; move, resize, write on them | stage 3 (shown when in a backup) | U |
| Photo from the camera | stage 3 | |
| Text file on new pages | stage 3 | |
| New page after this one | stage 3 | |
| Headings found by themselves; correct, refuse, switch off | stage 3 | |
| Mark a heading; list of headings | stage 3 (shown when in a backup) | U |
| Link to a page; "Linked from" | stage 3 (shown when in a backup) | U |

## PDF

| Feature | State | Tested |
|---|---|---|
| Open a PDF alone or beside the notes; swap, resize, close; opens again with the notebook | stage 4 | |
| Write on a PDF; remembered by the PDF's contents | stage 4 (kept in backups) | U |
| Save a marked copy | stage 4 | |
| Go to page; search with marked words; all pages in small | stage 4 | |
| Outline from the file, or made by Nib; correct, remove, add, start again | stage 4 (kept in backups); made outlines may differ a little | U |
| Join PDFs; take pages out; text stays selectable | stage 4 | |

## Recording and study

| Feature | State | Tested |
|---|---|---|
| Record while writing; goes on when Nib is not in front | stage 5; stops when the lid is closed or the laptop sleeps | |
| Tap writing to hear it; writing of the moment is marked; pause, 10 s back, speed | stage 5 (strokes carry the same time as on Android) | U |
| Rename, save a copy, delete | stage 5 (kept in backups) | U |
| Recordings locked with their notebook | stage 5 (the format is ready) | U |
| Flashcards: sets, cards, revise, growing intervals | stage 5 (kept in backups) | U |
| Cards from circled notes, with a drawing | stage 5 | |
| Study timer with breaks; time per day | stage 5; in the tray instead of Android's notification | |
| Exams and days left, also in the library | stage 5 | |

## Library

| Feature | State | Tested |
|---|---|---|
| New notebook; open at the page that was open last | trial | A |
| Covers, list, cards | part: covers; the rest is stage 2 | A |
| Rename, delete | stage 2 | |
| Cover colour or cropped picture | stage 2 (shown when in a backup) | U |
| Folders in folders; move to folder | stage 2 | |
| Labels; show only one label | stage 2 | |
| Lock with password; one password; change it; encrypted pages | part: locked notebooks from a backup can be opened; making them is stage 2 | U |
| Locked again after 5 minutes away, or at once | part | U |
| Search in titles, handwriting, typed text, tables and PDFs | stage 6 | |

## Files

| Feature | State | Tested |
|---|---|---|
| Restore an Android backup, formats 1 to 5 | trial | U, A with a file made by Android |
| Undo the last restore; a restore that was cut off loses nothing | trial | U, A |
| Back up now | trial | U |
| Android v4.6 restores a backup made by Windows | part: the file is checked with Android's rules; with the real Android app in stage 2 | U |
| Daily backup, last seven kept; recordings beside it; switches | stage 2 | |
| Folder for exports and backups | stage 2 | |
| Export notes as PDF, Word, JPEG; colour question; endless page | stage 6 | |

## The rest

| Feature | State | Tested |
|---|---|---|
| Settings screen | part | A |
| User guide in the app, rewritten for Windows | stage 6 | |
| Report after Nib closed by itself, without notes in it | part: the record is kept; the offer is stage 2 | |
| Look for a newer version | stage 6 | |
| Hold a button, or point at it, to see its name | trial | |
| Tap and hold, or right-click, for more choices | part | |
| Updating keeps the notes; removing the program keeps them too | trial; Android deletes them when the app is removed | A |
| No vibration when the resting eraser starts | differs: laptops cannot vibrate | |
