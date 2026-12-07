#!/bin/bash
# ============================================================
# Project Enron — MongoDB Seed Script
# Run this script to import all 5 collections into MongoDB
# ============================================================
# PREREQUISITES:
#   - MongoDB running locally OR MongoDB Atlas connection string
#   - mongoimport tool installed (comes with MongoDB tools)
#
# USAGE:
#   Local:  ./seed.sh
#   Atlas:  MONGO_URI="mongodb+srv://user:pass@cluster.mongodb.net" ./seed.sh
# ============================================================

DB_NAME="enron_early_warning"
MONGO_URI=${MONGO_URI:-"mongodb://localhost:27017"}
DATA_DIR="$(dirname "$0")/data"

echo ""
echo "=================================================="
echo "  PROJECT ENRON — Database Seeder"
echo "  Database: $DB_NAME"
echo "  Host:     $MONGO_URI"
echo "=================================================="
echo ""

collections=("companies" "financials" "executives" "regulatory_events" "risk_scores")

for col in "${collections[@]}"; do
  FILE="$DATA_DIR/$col.json"
  if [ -f "$FILE" ]; then
    echo "→ Importing $col..."
    mongoimport \
      --uri "$MONGO_URI" \
      --db "$DB_NAME" \
      --collection "$col" \
      --file "$FILE" \
      --jsonArray \
      --drop
    echo "  ✅ $col imported"
  else
    echo "  ❌ File not found: $FILE"
  fi
  echo ""
done

echo "=================================================="
echo "  Seed complete! Run verification:"
echo "  mongosh $MONGO_URI/$DB_NAME --eval 'db.getCollectionNames()'"
echo "=================================================="
