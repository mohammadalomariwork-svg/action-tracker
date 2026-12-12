# KUmmand Center — action items from meeting minutes: user guide

*For project managers who turn meeting minutes into action items. Last updated: 12 December 2026.*

**What it does.** You import the minutes of a project meeting (a PDF or Word file). KUmmand Center has them read by the document parsing service, then lists the actions it found as **proposals**. Nothing is created and nobody is assigned until you check each proposal and press **Create**. The action items are created by the same rules as on the action form, as if you had typed them.

**Who can use it.** Whoever manages the project (its project managers, the workspace's admins), while the project is Draft, Active or On Hold. Creating the action items also needs the right to create action items. Everyone who can see the project can open its Meetings and read them.

**When it is off.** An administrator switches the feature on in Admin Panel → AI document parsing. While it is off there is no Import button and no Retry: a project's Meetings view says "Importing minutes is switched off at the moment." Meetings already imported stay readable, and their proposals can still be reviewed and created. A file that was being read when it was switched off says "Reading meeting minutes was switched off before this document was read." — press **Retry** once it is on again.

## Import minutes

1. **Open the project** and choose **Meetings** in the view switch (Gantt | List | … | Meetings).
2. Choose **Import meeting minutes**. Pick the file: **PDF or Word (.docx), up to 10 MB**. A title is optional; left empty, it is read from the minutes.
3. **Read the sentence in the dialog before you send.** The file is sent to the document parsing service (ConverterAPI), which passes it to an AI model hosted **outside the university** to be read. **Do not upload minutes that are marked confidential.**
4. The meeting appears as **Processing** — "Reading the minutes — page 12 of 40" for a long scan. You can leave the page: a notification tells you when the minutes are ready or could not be read. Most minutes take under a minute; a long scanned file can take several minutes.
5. If the same file was imported to this project before, you are asked first: "Import it again as a new meeting? Its actions would be proposed a second time."

## Review and create

1. On the meeting, choose **Review**. The page shows what was read (title, number, date, place, summary, attendees, discussion items) and the **Proposed actions**.
2. For each proposal, choose **Edit** and check:
   - **Title and description** — as written in the minutes. Shorten the title if needed.
   - **Assignees** — "Suggested: … — not assigned until confirmed." **Nobody is assigned until you press Confirm, or choose people in Edit and Save.** When several people fit a name, or the owner is a unit ("Finance team"), choose the person yourself.
   - **Planned start and end** — a row without a planned end, or with a date a rule refuses (a weekend, a holiday, outside the milestone), says so: "Cannot be ticked yet — needs a planned end." Correct the date; nothing is changed for you.
   - **Priority and milestone** — none chosen = the project's General milestone.
3. **Save** each row you changed. Only saved rows can be ticked.
4. **Tick** the rows to create. Actions the minutes mark as completed ("Completed in the minutes") and actions that look like one already created from an earlier meeting ("Possibly tracked already as ACT-…") are not ticked for you. Skip a proposal you do not want to track.
5. Press **Create N action items** and confirm. Each one carries "From meeting — title, meeting no., date, action no." on its page. A row that is refused keeps its reason on the row; correct it and create again.
6. When nothing is left to do, finish the review. A finished review can be re-opened.

## If something is not right

| You see | Do this |
|---|---|
| "Importing minutes is switched off at the moment." | Ask your administrator. |
| "The file is larger than 10 MB." | Save the scan in black and white (or at 200 dpi), or split the file, and import again. |
| "The file is not a readable PDF or Word (.docx) document." / "Only PDF and Word (.docx) files can be imported as minutes." | Open the file and save it as PDF or Word (.docx). An old Word file (.doc), a picture or a file only renamed to .pdf is not accepted. |
| "This document was not recognised as meeting minutes." | Check that you chose the minutes. Remove the meeting. |
| "Reading the document took too long. Press Retry." | Press **Retry** later. If it happens again for a long scan, ask your administrator: the longest wait is a setting. |
| "The document service is not available at the moment." / "The document service could not be reached. …" / "The document service did not answer in time. Try again." | The service is down or busy. Press **Retry** later. If it lasts, tell Digital Services. |
| "The document service restarted before it finished reading the document. Press Retry." / "The import was interrupted while the file was being sent. Press Retry." / "The result is no longer available. Press Retry to read the file again." | Press **Retry**. The stored file is sent again. |
| "The document could not be read this time. Try again." | Press **Retry** once. If it happens again, the file itself may not be readable — for example a PDF that asks for a password: save a copy without the password, remove the meeting and import the copy. |
| "The document service did not accept the application's key. Ask an administrator…" | Ask your administrator. Retry once they have fixed it. |
| "You can import at most 10 minutes files an hour. The next import can start at … UTC." | Wait until then (the time is UTC: add 4 hours for Abu Dhabi). |
| A suggested person is wrong | Choose the right person in **Edit**. Suggestions are never assignments. |

Questions and problems: Digital Services, Enterprise Applications.
