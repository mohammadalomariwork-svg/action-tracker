/* =====================================================================================
   RESET-1-counts.sql  (RESET-1, 2026-12-23) — the accepted count of every step of the plan
   (RESET-1-common.sql), included with :r by RESET-1-delete.sql and RESET-1-proof.sql.
   Written by Invoke-Reset1.ps1 -Step counts from the recount: results\20261223-133434-proof-PRODUCTION-recount.txt
   (SHA-256 d18cc732049eb90155f352d1125d21290983893c0d93f3c3be985517043c310c). The dry run and the commit run both use this file.
   ===================================================================================== */
UPDATE p SET p.Expected = v.n
  FROM #reset1_plan p
  JOIN (VALUES (1, 0), (2, 6), (3, 17), (4, 2), (5, 9), (6, 3), (7, 122), (8, 6), (9, 3), (10, 8), (11, 105), (12, 10), (13, 2), (14, 25), (15, 19), (16, 7), (17, 1), (18, 15), (19, 0), (20, 36), (21, 9), (22, 20), (23, 78), (24, 39), (25, 79), (26, 6), (27, 2), (28, 2), (29, 5), (30, 9), (31, 1), (32, 113), (33, 7), (34, 4), (35, 15), (36, 12), (37, 2), (38, 332)) v(s, n) ON v.s = p.Step;
IF (SELECT COUNT(*) FROM #reset1_plan WHERE Expected IS NOT NULL) <> 38 OR (SELECT COUNT(*) FROM #reset1_plan) <> 38
    THROW 51014, N'RESET-1: RESET-1-counts.sql does not cover exactly the steps of the plan.', 1;
GO
