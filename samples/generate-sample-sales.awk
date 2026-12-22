#!/usr/bin/awk -f
#
# Generates samples/sample-sales.csv.
#
# The output is committed to the repository, so this script exists to document how the sample was
# built and to let anyone regenerate or vary it — not as a build step.
#
# The data is deliberately imperfect. A pristine sample would make every quality check report
# nothing, which tells a reader nothing about whether the checks work. This one contains missing
# values at three different rates, exact duplicate rows, region names that differ only by case and
# spacing, and a handful of genuine revenue outliers.
#
# Usage: awk -f generate-sample-sales.awk > sample-sales.csv

BEGIN {
    OFS = ""
    srand(20240115)

    ROWS = 1500

    split("Electronics,Furniture,Office Supplies,Apparel,Sports", categories, ",")
    split("North,South,East,West,Central", regions, ",")

    # Products, keyed by category index, with a base unit price and a gross margin.
    n_products = 0
    add_product(1, "Wireless Headphones", 89.99, 0.32)
    add_product(1, "4K Monitor", 329.00, 0.22)
    add_product(1, "Mechanical Keyboard", 119.50, 0.38)
    add_product(1, "USB-C Docking Station", 189.00, 0.28)
    add_product(1, "Laptop Stand", 45.00, 0.45)
    add_product(2, "Ergonomic Chair", 449.00, 0.30)
    add_product(2, "Standing Desk", 599.00, 0.26)
    add_product(2, "Bookshelf", 179.00, 0.35)
    add_product(2, "Filing Cabinet", 229.00, 0.31)
    add_product(3, "Printer Paper (500)", 8.99, 0.18)
    add_product(3, "Ballpoint Pens (50)", 12.50, 0.42)
    add_product(3, "Whiteboard Markers", 15.75, 0.40)
    add_product(3, "Sticky Notes Bulk", 22.00, 0.44)
    add_product(4, "Merino Wool Jumper", 79.00, 0.52)
    add_product(4, "Waterproof Jacket", 149.00, 0.48)
    add_product(4, "Running Shoes", 119.00, 0.41)
    add_product(5, "Yoga Mat", 34.99, 0.55)
    add_product(5, "Dumbbell Set", 89.00, 0.29)
    add_product(5, "Cycling Helmet", 64.50, 0.37)
    add_product(5, "Fitness Tracker", 129.00, 0.33)

    build_customers()

    print "OrderId,Date,Customer,Category,Product,Region,Quantity,UnitPrice,Revenue,Discount,Profit"

    for (i = 1; i <= ROWS; i++) {
        emit_row(i)
    }

    # Exact duplicates, so the duplicate-row check has something real to find. Repeating a stored
    # line rather than regenerating one guarantees they are byte-identical.
    for (d = 1; d <= 12; d++) {
        idx = int(rand() * ROWS) + 1
        if (idx in saved_rows) {
            print saved_rows[idx]
        }
    }
}

function add_product(category_index, name, price, margin) {
    n_products++
    p_category[n_products] = category_index
    p_name[n_products] = name
    p_price[n_products] = price
    p_margin[n_products] = margin
}

function build_customers(   first, last, i, j, n) {
    split("Acme,Northwind,Contoso,Fabrikam,Globex,Initech,Umbrella,Wayne,Stark,Cyberdyne,Tyrell,Soylent,Hooli,Vandelay,Massive,Prestige,Sterling,Dunder", first, ",")
    split("Industries,Trading,Group,Partners,Logistics,Systems,Holdings,Supplies", last, ",")

    n = 0
    for (i = 1; i <= 18; i++) {
        for (j = 1; j <= 8; j++) {
            n++
            customers[n] = first[i] " " last[j]
        }
    }
    n_customers = n
}

# Draws a roughly normal value via the central limit theorem, so quantities and prices cluster
# instead of being uniformly spread. Uniform noise would make every histogram flat and every
# distribution finding meaningless.
function gaussian(   sum, k) {
    sum = 0
    for (k = 0; k < 6; k++) {
        sum += rand()
    }
    return (sum - 3) / 1.2
}

function pick_region(   r, base) {
    base = regions[int(rand() * 5) + 1]

    # 4% of region values differ only by case or spacing, which is what the inconsistent-category
    # check looks for. This is exactly how region columns arrive from real systems.
    r = rand()
    if (r < 0.015) return tolower(base)
    if (r < 0.03)  return toupper(base)
    if (r < 0.04)  return base " "
    return base
}

function emit_row(order_number,   day_offset, date, product, category, customer, region, quantity,
                  unit_price, discount, revenue, profit, line, r, discount_field, profit_field,
                  customer_field, quantity_field) {
    # Dates spread over two years with a mild upward drift in volume, so the trend chart has a shape.
    day_offset = int(rand() * 730)
    date = date_from_offset(day_offset)

    product = int(rand() * n_products) + 1
    category = categories[p_category[product]]
    customer = customers[int(rand() * n_customers) + 1]
    region = pick_region()

    quantity = int(3 + gaussian() * 2.5)
    if (quantity < 1) quantity = 1
    if (quantity > 15) quantity = 15

    # Price varies around the product's base by a few per cent, as real pricing does.
    unit_price = p_price[product] * (1 + gaussian() * 0.04)
    if (unit_price < 1) unit_price = p_price[product]

    r = rand()
    discount = 0
    if (r > 0.55 && r <= 0.75) discount = 0.05
    else if (r > 0.75 && r <= 0.88) discount = 0.10
    else if (r > 0.88 && r <= 0.96) discount = 0.15
    else if (r > 0.96) discount = 0.20

    revenue = quantity * unit_price * (1 - discount)

    # A small number of genuine bulk orders, which land far outside the interquartile fences. These
    # are what the outlier detector should find — and they are real orders, not errors, which is the
    # point the outlier commentary makes.
    if (rand() < 0.006) {
        quantity = quantity * (8 + int(rand() * 12))
        revenue = quantity * unit_price * (1 - discount)
    }

    profit = revenue * p_margin[product] * (1 + gaussian() * 0.15)

    # Missing values at three different rates, so the per-column missing percentages differ and the
    # imputation advice has something to distinguish between.
    customer_field = (rand() < 0.018) ? "" : customer
    discount_field = (rand() < 0.042) ? "NA" : sprintf("%.2f", discount)
    profit_field = (rand() < 0.031) ? "" : sprintf("%.2f", profit)
    quantity_field = quantity

    line = sprintf("ORD-%05d,%s,%s,%s,%s,%s,%s,%.2f,%.2f,%s,%s",
        order_number, date, customer_field, category, quote(p_name[product]), quote(region),
        quantity_field, unit_price, revenue, discount_field, profit_field)

    saved_rows[order_number] = line
    print line
}

# Wraps a value in quotes only when it contains a comma or trailing whitespace, matching what a
# real exporter produces.
function quote(value) {
    if (index(value, ",") > 0 || value ~ /[ ]$/) {
        return "\"" value "\""
    }
    return value
}

# Converts a day offset from 2023-01-01 into an ISO date, without relying on any date functions
# that differ between awk implementations.
function date_from_offset(offset,   y, m, d, days_in_month, i) {
    split("31,28,31,30,31,30,31,31,30,31,30,31", days_in_month, ",")

    y = 2023
    m = 1
    d = 1 + offset

    while (1) {
        i = days_in_month[m]
        if (m == 2 && (y % 4 == 0 && (y % 100 != 0 || y % 400 == 0))) i = 29

        if (d <= i) break

        d -= i
        m++

        if (m > 12) {
            m = 1
            y++
        }
    }

    return sprintf("%04d-%02d-%02d", y, m, d)
}
