If (ds.Customer.all().length = 0)
	var $customer : cs.CustomerEntity
	$customer := ds.Customer.new()
	$customer.name := "Acme"
	$customer.city := "Paris"
	$customer.salesRep := "alice"
	$customer.points := 12.5
	$customer.active := True
	$customer.created := Current date
	$customer.metadata := New object("tier"; "gold")
	$customer.save()
	$customer := ds.Customer.new()
	$customer.name := "Globex"
	$customer.city := "Lyon"
	$customer.salesRep := "bob"
	$customer.points := 4
	$customer.active := False
	$customer.created := Current date
	$customer.metadata := New object("tier"; "silver")
	$customer.save()

	var $order : cs.OrderEntity
	$order := ds.Order.new()
	$order.customerID := 1
	$order.label := "First order"
	$order.total := 99.5
	$order.orderedAt := Current date
	$order.save()
End if
