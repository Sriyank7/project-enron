@echo off
REM ============================================================
REM Project Enron — Windows Seed Script
REM Run this to import all 5 collections into MongoDB
REM ============================================================

set DB=enron_early_warning
set URI=mongodb://localhost:27017
set DIR=%~dp0data

echo.
echo ==================================================
echo   PROJECT ENRON — Database Seeder (Windows)
echo   Database: %DB%
echo ==================================================
echo.

echo Importing companies...
mongoimport --uri "%URI%" --db %DB% --collection companies --file "%DIR%\companies.json" --jsonArray --drop
echo.

echo Importing financials...
mongoimport --uri "%URI%" --db %DB% --collection financials --file "%DIR%\financials.json" --jsonArray --drop
echo.

echo Importing executives...
mongoimport --uri "%URI%" --db %DB% --collection executives --file "%DIR%\executives.json" --jsonArray --drop
echo.

echo Importing regulatory_events...
mongoimport --uri "%URI%" --db %DB% --collection regulatory_events --file "%DIR%\regulatory_events.json" --jsonArray --drop
echo.

echo Importing risk_scores...
mongoimport --uri "%URI%" --db %DB% --collection risk_scores --file "%DIR%\risk_scores.json" --jsonArray --drop
echo.

echo ==================================================
echo   Seed complete!
echo   Run verification:
echo   mongosh %URI%/%DB% --eval "db.getCollectionNames()"
echo ==================================================
pause
