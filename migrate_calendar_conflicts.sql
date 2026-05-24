ALTER TABLE `GoogleCalendarTokens`
  ADD COLUMN `AutoRescheduleEnabled` tinyint(1) NOT NULL DEFAULT 0,
  ADD COLUMN `LastConflictCheckAt` datetime(6) NULL;

CREATE TABLE IF NOT EXISTS `CalendarConflicts` (
  `CalendarConflictId` int NOT NULL AUTO_INCREMENT,
  `UserId` int NOT NULL,
  `TaskItemId` int NULL,
  `ReminderId` int NULL,
  `ConflictingEventTitle` longtext NOT NULL,
  `ConflictStart` datetime(6) NOT NULL,
  `ConflictEnd` datetime(6) NOT NULL,
  `IsResolved` tinyint(1) NOT NULL DEFAULT 0,
  `DetectedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`CalendarConflictId`),
  KEY `IX_CalendarConflicts_UserId` (`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260509010000_AddCalendarConflicts', '9.0.0');
